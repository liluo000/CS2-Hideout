using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Modules.Utils;
using HideoutShared;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Cvars;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace HideoutRoom;

public sealed partial class Room : BasePlugin
{
    public override string ModuleName => "HideoutRoom";
    public override string ModuleVersion => "4.1.3";
    public override string ModuleAuthor => "Hideout";
    private Plan? config;
    private string summary = "";
    Channel? channel;
    bool rotate, started, loaded, ending;
    string result="等待队长", relay="";
    int ack, index=-1, ticks;
    int switchTicks;
    Plan? changing, boot;
    bool bootRotate, modeReloaded;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr GetCommandLineW();
    public override void Load(bool hotReload)
    {
        if (!OperatingSystem.IsWindows()) return;
        var cmd=Marshal.PtrToStringUni(GetCommandLineW())??"";
        if (!Regex.IsMatch(cmd,@"(?:^|\s)-insecure(?=\s|$)",RegexOptions.IgnoreCase) ||
            Regex.IsMatch(cmd,@"(?:^|\s)-dedicated(?=\s|$)",RegexOptions.IgnoreCase)) return;
        var file=Path.Combine(ModuleDirectory,".session");
        if(!File.Exists(file) || new FileInfo(file).Length!=64) return;
        string key=File.ReadAllText(file);
        channel=new Channel(key);
        boot=Plan.Decode(RoomActions.InitialCode(key));
        bootRotate=key[63]=='1';
        RegisterListener<Listeners.OnMapStart>(MapStart);
        RegisterListener<Listeners.OnMapEnd>(()=>{index=-1; started=false; relay=""; ending=true; GameUnload();});
        AddTimer(0.5f, Pulse, TimerFlags.REPEAT);
        GameLoad(); loaded=true;
        if(!string.IsNullOrEmpty(Server.MapName)) MapStart(Server.MapName);
    }
    public override void Unload(bool hotReload)
    {
        channel?.Dispose(); channel=null;
        if(loaded) GameUnload();
        loaded=false;
    }
    void MapStart(string name)
    {
        modeReloaded = changing != null;
        ending=false; index=Array.IndexOf(Plan.Maps,name.ToLowerInvariant());
        ticks=0; relay=""; summary=""; rotateNow=false; started=false;
        if(index<0) { config=null; rotate=false; result="请先进入支持的练习图"; }
        else if(changing!=null && changing.Arena==index) config=changing;
        else if(boot!=null && boot.Arena==index)
        {
            config=boot; rotate=bootRotate; boot=null;
        }
        else if(config!=null) config=config with {Arena=index};
        if(index>=0) result=config!=null ? "正在自动开局" : "等待队长";
        changing=null; switchTicks=0;
        GameMapStart(name);
    }
    static int EngineMode(Plan p) => p.Mode == Challenge.Normal ? 1 : 0;
    static bool WrongMode(Plan p) =>
        ConVar<int>.Find("game_mode") is { } mode && mode.Value != EngineMode(p);
    void Switch(Plan target)
    {
        string name=Plan.Maps[target.Arena];
        if(!Server.IsMapValid(name)) { result="地图不可用"; return; }
        changing=target; switchTicks=0; result="切换地图中";relay="";
        // The stock reward table, team damage and item limits load with the map.
        Server.ExecuteCommand($"game_type 0;game_mode {EngineMode(target)};changelevel {name}");
    }
    void Apply(Request req)
    {
        ack=req.Id;
        Plan p=req.Plan;
        if(index<0 || changing!=null) {result="请先进入支持的练习图"; return;}
        if(req.SubmittedMap is int origin && origin!=index)
        {result="地图已变更，请重新操作";return;}
        if(req.Action=="map" && p.Arena==index)
        {result="已在目标地图，保留当前比赛";return;}
        if(req.Action=="map" || (req.Action=="start" && (p.Arena!=index || WrongMode(p) ||
            (config!=null && EngineMode(config)!=EngineMode(p)))))
        {
            rotate=req.Rotate;
            Switch(p); return;
        }
        if(req.Action!="start")
        {
            if(!started || config==null) {result="请先应用开局";return;}
            if(req.Action=="next" && config.Mode==Challenge.Normal)
            { result="竞技回合自动继续，比分已保留"; return; }
            if(req.Action=="next") p=config;
            else if(config.Mode!=p.Mode || config.Side!=p.Side || index!=p.Arena)
            {result="换图或换阵营需重新开局";return;}
        }
        if(RoomActions.Known(req.Action))
        {
            // Use the active mode and side, never untrusted parameters from a stale window.
            if(config==null || !RoomActions.Allowed(req.Action,config.Mode,config.Side))
            { result="当前玩法不支持此操作"; return; }
            if(RoomActions.RelativeRoster(req.Action))
            {
                if(ActiveGame is not { Mode:Challenge.Normal } live)
                {result="请先进入经典人机";return;}
                // Resolve our/opposing team on the game thread, after any
                // halftime switch between the click and the next server tick.
                bool ally=req.Action.StartsWith("ally",StringComparison.Ordinal);
                string team=(ally ? live.Side : 1-live.Side)==0 ? "ct" : "t";
                result=Quick(team+(req.Action.EndsWith("add",StringComparison.Ordinal)?"add":"sub"));
            }
            else if(req.Action is "ctadd" or "ctsub" or "tadd" or "tsub" &&
                    req.SubmittedSide is int last && ActiveGame?.Side!=last)
                result="刚刚换边，请核对 CT / T 后重试";
            else if(RoomActions.Roster(req.Action)) result=Quick(req.Action);
            else if(RoomActions.Scouts(req.Action)) result=Scouts(req.Action=="scoutson");
            else if(req.Action.StartsWith("gun",StringComparison.Ordinal)) result=SetLoadout(req.Action);
            else
            {
                Server.ExecuteCommand(RoomActions.ConsoleText(req.Action));
                result=req.Action=="reroll" ? "已请求重抽，下次出生生效" :
                    req.Action.StartsWith("style",StringComparison.Ordinal) ? "已发送报告样式指令" : "已发送私房规则指令";
            }
            return;
        }
        boot=null;
        GameApply(p,req.Action);
        started=true; config=p; rotate=req.Rotate;
        result=req.Action=="tune"?"已应用调整":req.Action=="next"?"已切换轮次":"已应用开局";
    }
    void Pulse()
    {
        if(!loaded || channel==null)return;
        try
        {
            ticks++;
            if(!ending && index<0 && !string.IsNullOrEmpty(Server.MapName) && Array.IndexOf(Plan.Maps,Server.MapName)>=0)
                MapStart(Server.MapName);
            if(changing!=null && ++switchTicks>50) {changing=null;result="换图超时，请重试";}
            var players=Utilities.GetPlayers().Where(p=>p.IsValid&&!p.IsHLTV).ToArray();
            int human=players.Count(p=>!p.IsBot);
            if(index>=0 && changing==null && human>0)
            {
                if(ticks%6==1 || relay=="") relay=ServerIdentity.Current();
                if(!started && config!=null && ticks>5)
                {
                    if (WrongMode(config))
                    {
                        // A manually opened map can override Steam's mode.
                        // Try one reload only. Do not play a casual match under
                        // an incorrect competitive label if the engine refuses.
                        if (!modeReloaded) { modeReloaded=true; Switch(config); }
                        else result=EngineMode(config)==1 ? "请在练习中选择竞技并重新开局" : "请在练习中选择休闲并重新开局";
                    }
                    else { GameApply(config,"start"); started=true; result="已应用开局"; }
                }
                if(started)GameTick();
                if(rotateNow)
                {
                    rotateNow=false;
                    if(rotate && config!=null) Switch(config with {Arena=(index+1)%Plan.Maps.Length});
                }
                if(changing==null && ticks>4 && channel.Take() is Request req) Apply(req);
            }
            else relay="";
            string brief=summary.Replace('|','/').Replace('\r',' ').Replace('\n',' ');
            if(brief.Length>100)brief=brief[..100];
            int ct=players.Count(p=>p.IsBot && p.Team==CsTeam.CounterTerrorist);
            int t=players.Count(p=>p.IsBot && p.Team==CsTeam.Terrorist);
            int activeSide=ActiveGame?.Side ?? config?.Side ?? 0;
            channel.Publish($"{ack}|{result}|{index}|{human}|{players.Length-human}|{relay}|{(started ? config?.Code : "")}|{(rotate?1:0)}|{brief}|{ct}|{t}|{activeSide}");
        }
        catch(Exception e)
        {
            result="服务器暂未就绪";
            channel.Publish($"{ack}|{result}|-1|0|0|||0|{e.GetType().Name}");
        }
    }
}
