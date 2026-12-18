using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

// Runs under .NET Framework 4.8 x64. The test host uses a unique random pipe and
// is controlled over anonymous stdio. All requests below use the real named pipe.
static partial class Client
{
    static Process host;
    static string key;
    static int passed;
    static readonly UTF8Encoding StrictUtf8=new UTF8Encoding(false,true);
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("Failed: "+message);
        passed++; Console.WriteLine("PASS "+message);
    }
    static string Clock(string request)
    {
        host.StandardInput.WriteLine(request); host.StandardInput.Flush();
        return host.StandardOutput.ReadLine();
    }
    static string Query(string wire)
    {
        using (var pipe=new NamedPipeClientStream(".","Hideout4."+key.Substring(0,24),PipeDirection.InOut,PipeOptions.Asynchronous))
        {
            pipe.Connect(1500);
            byte[] input=Encoding.ASCII.GetBytes(wire);
            pipe.Write(input,0,input.Length);
            using (var sr=new StreamReader(pipe,StrictUtf8,false,512))
            {
                var response=sr.ReadLineAsync();
                if (!response.Wait(3200)) throw new TimeoutException("No response from host");
                return response.Result;
            }
        }
    }
    static string Send(string body) { return Query(key+"|"+body+"\n"); }
    static void Test()
    {
        string ready=host.StandardOutput.ReadLine();
        if (ready==null) throw new Exception("Mock host failed to start.");
        var header=ready.Split(' ');
        key=header[1];
        Check(header[0]=="READY" && key.Length==64 && int.Parse(header[2])==16,"Host identity and session checks: "+header[2]);
        string initial=Send("poll");
        Check(initial=="0|等待队长|0|2|0|[A:1:123456789:54321]||0|测试房间","ASCII request, UTF8 state and synthetic relay");
        DesktopInitial();
        var wrongKey=key.Substring(0,63)+(key[63]=='a'?"b":"a");
        Check(Query(wrongKey+"|poll\n")=="DENY","different token with identical pipe name denied");
        Check(Query(key+"|poll\r\n")==initial,"Windows CRLF polls behave like LF");
        Check(Query(key+"|po\rll\r\n")=="DENY","CR within command rejected");
        Check(Query(key+"|1|tune|0205304|0\r\npoll\r\n")=="DENY","second line in same request rejected");
        foreach (string bad in new[]{
            "", "poll|extra","0|start|0205304|0","-1|start|0205304|0","2147483648|start|0205304|0",
            "1|ctadd;quit|0205304|0","1|gun30|0205304|0","1|gun-1|0205304|0","1|style3|0205304|0",
            "1|hello|0205304|0","1|start|5205304|0","1|start|0505304|0","1|start|0225304|0",
            "1|start|0200304|0","1|start|0206304|0","1|start|0205404|0","1|start|0205334|0",
            "1|start|0205305|0","1|start|0205304|2","1|tune|0205304|1|extra",
            "1|tune|0205304|1\npoll","1|tune|0205304|true","1|tune|0205304|","1|tune|0205304"
        }) Check(Send(bad)=="DENY","malformed request rejected: "+bad.Replace("\n","\\n"));
        Check(Clock("take")=="EMPTY","malformed inputs leave queue empty");
        Check(Send("1|start|0205304|1")==initial,"submit returns last observed status");
        Check(Send("2|next|0205304|0")=="WAIT","second command while pending");
        Check(Send("1|start|0205304|1")==initial,"retry does not enqueue duplicate");
        Check(Clock("take")=="1|start|0205304|1","tick consumes exact payload");
        string state=Send("poll");
        Check(state=="1|已应用调整|2|2|5|[A:1:123456789:54321]|0205304|1|第 3 波 · 好友配合","ack and Unicode preserved");
        Check(Send("1|tune|0204304|0")==state && Clock("take")=="EMPTY","reused sequence cannot replace payload");
        foreach (var pair in new[]{"2|tune|0204304|0","3|next|0204304|1","4|map|4411324|0"})
        {
            var answer=pair[0]=='2' ? Query(key+"|"+pair+"\r\n") : Send(pair);
            Check(answer==state,"request "+pair+(pair[0]=='2' ? " with CRLF":" with LF"));
            Check(Clock("take")==pair,"tick "+pair);
            state=Send("poll");
            Check(state.Split('|')[0]==pair.Substring(0,1),"published ack "+pair.Substring(0,1));
        }
        Check(Send("2|tune|0204304|0")==state && Clock("take")=="EMPTY","old sequence ignored");
        Check(Send("5|next|0204304|1")==state,"enqueued for expiry");
        Thread.Sleep(5250);
        Check(Send("poll")=="WAIT","stale heartbeat");
        Check(Clock("take")=="EMPTY","expired request not applied");
        Check(Clock("refresh")=="OK" && Send("poll")==state,"heartbeat resumes");
        Check(Send("6|map|4312311|0")==state && Clock("take")=="6|map|4312311|0","next fresh request can be applied");
        state=Send("poll");
        foreach (string pair in new[]{"7|ctadd|4312311|0","8|tsub|4312311|0","9|gun21|0001211|1",
            "10|allyadd|0004202|0","11|allysub|0004202|0","12|enemyadd|0004202|0","13|enemysub|0004202|0"})
        {
            Check(Send(pair)==state && Clock("take")==pair,"one quick action "+pair);
            state=Send("poll");
        }
        Check(Query(key+"|"+new string('z',112)+"\n")==null,"oversize input closed");
        Check(Send("poll")==state,"reconnected after oversized input");
        Check(Query(key+"|poll")==null,"no newline times out without execution");
        Check(Send("poll")==state,"recovers from missing newline");
        Console.WriteLine("Passed "+passed+" IPC checks");
        int baseline=passed;
        DesktopRoundTrips();
        CheckPlans();
        Console.WriteLine("Passed "+(passed-baseline)+" additional desktop checks");
    }
    public static int Main(string[] args)
    {
        try
        {
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            var info=new ProcessStartInfo(args[0],"\""+Path.Combine(dir,"Host.dll")+"\"") {
                WorkingDirectory=dir,CreateNoWindow=true,UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,
                StandardOutputEncoding=StrictUtf8
            };
            using(host=Process.Start(info))
            {
                try { Test(); }
                finally
                {
                    if (!host.HasExited) { host.StandardInput.WriteLine("end"); host.StandardInput.Close(); host.WaitForExit(3000); }
                }
            }
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
