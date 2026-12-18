using System.IO.Pipes;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Globalization;

namespace HideoutRoom;

internal sealed record Plan(int Mode,int Arena,int Side,int Count,int Skill,int Aim,int Nades)
{
    public static readonly string[] Maps = ["de_dust2","de_mirage","de_inferno","de_nuke","de_ancient"];
    public string Code => $"{Mode}{Arena}{Side}{Count}{Skill}{Aim}{Nades}";
    internal static Plan? Decode(string s)
    {
        if (!Regex.IsMatch(s,@"\A[0-4][0-4][01][1-5][0-3][0-2][0-4]\z")) return null;
        return new(s[0]-48,s[1]-48,s[2]-48,s[3]-48,s[4]-48,s[5]-48,s[6]-48);
    }
}

internal sealed record Request(int Id,string Action,Plan Plan,bool Rotate,int? SubmittedSide=null,int? SubmittedMap=null);

// The game thread never waits on the UI. Pending commands expire if the host stops ticking.
internal sealed class Channel : IDisposable
{
    readonly CancellationTokenSource stop = new();
    readonly string token;
    volatile string view = "0|等待房间|-1|0|0|||0|准备中";
    Request? pending;
    int high;
    long lastPulse, submitted;
    public Channel(string key)
    {
        if (!Regex.IsMatch(key,@"\A[a-fA-F0-9]{64}\z")) throw new ArgumentException("Invalid session.");
        token=key;
        _=Task.Run(Run);
    }
    public void Publish(string value)
    {
        view=value;
        Interlocked.Exchange(ref lastPulse,Environment.TickCount64);
    }
    public Request? Take()
    {
        var cmd=Interlocked.Exchange(ref pending,null);
        return Environment.TickCount64 - Interlocked.Read(ref submitted) < 5000 ? cmd : null;
    }
    string Handle(string line)
    {
        string[] a=line.Split('|');
        if (a.Length<2 || a[0]!=token) return "DENY";
        if (Environment.TickCount64-Interlocked.Read(ref lastPulse)>4500) return "WAIT";
        if (a[1]=="poll" && a.Length==2) return view;
        if (a.Length!=5 || !int.TryParse(a[1],NumberStyles.None,CultureInfo.InvariantCulture,out int id) || id<1 ||
            (a[2] is not ("start" or "tune" or "next" or "map") && !HideoutShared.RoomActions.Known(a[2])) || Plan.Decode(a[3]) is not Plan p ||
            a[4] is not ("0" or "1")) return "DENY";
        if (id>high)
        {
            if (Volatile.Read(ref pending)!=null) return "WAIT";
            high=id;
            Interlocked.Exchange(ref submitted,Environment.TickCount64);
            // The last published snapshot is immutable. Use it to protect
            // queued CT/T commands and map requests across transitions.
            var snapshot=view.Split('|');
            int? side=snapshot.Length==12 && snapshot[11] is "0" or "1" ? snapshot[11][0]-'0' : null;
            int? map=snapshot.Length>=9 && int.TryParse(snapshot[2],out int arena) && arena>=0 ? arena : null;
            Interlocked.Exchange(ref pending,new Request(id,a[2],p,a[4]=="1",side,map));
        }
        return view;
    }
    async Task Run()
    {
        var ct=stop.Token;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var pipe=new NamedPipeServerStream("Hideout4."+token[..24],PipeDirection.InOut,1,
                    PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly,512,2048);
                await pipe.WaitForConnectionAsync(ct);
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(1200);
                byte[] input=new byte[160];
                int n=0;
                while(n<input.Length)
                {
                    int read=await pipe.ReadAsync(input.AsMemory(n),deadline.Token);
                    if(read==0)break;
                    n+=read;
                    if(input[n-1]==10)break;
                }
                if(n==0 || input[n-1]!=10) continue;
                string result=Handle(Encoding.ASCII.GetString(input,0,n-1).TrimEnd('\r'));
                await pipe.WriteAsync(Encoding.UTF8.GetBytes(result+"\n"),deadline.Token);
                // Wait for the reader to close before disposing the server handle.
                await pipe.ReadAsync(input.AsMemory(0,1),deadline.Token);
            }
            catch (Exception) { if(!ct.IsCancellationRequested) await Task.Delay(120); }
        }
    }
    public void Dispose() => stop.Cancel();
}

internal static class ServerIdentity
{
    [DllImport("steam_api64.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern ulong SteamGameServer_GetSteamID();
    [DllImport("steam_api64.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern int SteamGameServer_GetHSteamUser();
    public static string Format(ulong id)
    {
        // Only anonymous public-universe server IDs are join addresses. Never export player IDs.
        if ((id>>56)!=1 || ((id>>52)&15)!=4 || (uint)id==0) return "";
        return FormattableString.Invariant($"[A:1:{(uint)id}:{(id>>32)&0xfffff}]");
    }
    public static string Current()
    {
        try { return SteamGameServer_GetHSteamUser()!=0 ? Format(SteamGameServer_GetSteamID()) : ""; }
        catch { return ""; }
    }
}
