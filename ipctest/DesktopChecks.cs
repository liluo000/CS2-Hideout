using System;
using System.IO;
using System.Text;
using Hideout;

// Compiled with the production Link.cs, BotPlan.cs and Party.cs on .NET Framework.
static partial class Client
{
    const string Relay="[A:1:123456789:54321]";
    static void Reject<T>(Action action,string label) where T : Exception
    {
        try { action(); }
        catch (T) { Check(true,label); return; }
        throw new Exception("Should reject: "+label);
    }
    static bool Same(BotPlan a,BotPlan b)
    {
        return a!=null && b!=null && a.Enhanced==b.Enhanced && a.Mode==b.Mode && a.Rotate==b.Rotate &&
            a.Arena==b.Arena && a.Side==b.Side && a.Count==b.Count && a.Skill==b.Skill && a.Aim==b.Aim && a.Nades==b.Nades;
    }
    static void DesktopInitial()
    {
        var state=RoomState.Fetch(key,"poll");
        Check(state!=null && state.Ack==0 && state.People==2 && state.Bots==0 && state.Arena==0 &&
            state.Plan==null && state.Relay==Relay && state.Reply=="等待队长" && state.Description=="测试房间",
            "desktop reads initial Unicode status before a plan exists");
        Check(RoomState.Fetch(null,"poll")==null && RoomState.Fetch(key.Substring(0,63),"poll")==null,
            "desktop ignores invalid session length");
        string invalid=key.Substring(0,63)+(key[63]=='f'?"0":"f");
        Check(RoomState.Fetch(invalid,"poll")==null && RoomState.Fetch(key,"1|tune|0200304|0")==null &&
            Clock("take")=="EMPTY","desktop rejects denied requests without queueing");
    }
    static void DesktopRoundTrips()
    {
        Check(Clock("refresh")=="OK","resume mock clock");
        int ack=13;
        var original=RoomState.Fetch(key,"poll");
        Check(original!=null && original.Ack==ack && original.Plan.Code()=="0004202","desktop receives existing room");
        foreach (string code in new[]{"0004100","0005324","1112323","2201212","3313001","4415124"})
        {
            var plan=BotPlan.Decode(code,code[0]!='0');
            string request=(ack+1)+(code=="0005324"?"|tune|":"|start|")+plan.Code()+(plan.Rotate?"|1":"|0");
            var queued=RoomState.Fetch(key,request);
            Check(queued!=null && queued.Ack==ack,"desktop command awaits server tick "+code);
            Check(RoomState.Fetch(key,(ack+2)+"|next|0004311|0")==null,"desktop handles WAIT "+code);
            Check(Clock("take")==request,"mock host consumed actual desktop payload "+code);
            var result=RoomState.Fetch(key,"poll");
            ack++;
            Check(result!=null && result.Ack==ack && result.People==2 && result.Bots==plan.Count &&
                result.Arena==plan.Arena && result.Relay==Relay && result.Reply=="已应用调整" &&
                result.Description=="第 3 波 · 好友配合" && Same(plan,result.Plan),"desktop receives exact result "+code);
            var retry=RoomState.Fetch(key,ack+"|tune|0303322|1");
            Check(retry!=null && Same(plan,retry.Plan) && Clock("take")=="EMPTY","retry id leaves plan unchanged "+code);
        }
        var single=RoomState.Parse("1|已开局|0|1|5||0004202|0|单排|1|4");
        Check(single!=null && single.CTBots==1 && single.TBots==4 && single.People==1 && single.Side==0,"live solo roster");
        var switched=RoomState.Parse("1|已开局|0|1|3||0003202|0|下半场|3|0|1");
        Check(switched!=null && switched.Side==1 && switched.Plan.Side==0 && switched.CTBots==3,"live side distinct from opening side");
        foreach(var wrong in new[]{"2","-1","","00","X","1|0"})
            Check(RoomState.Parse("1|ok|0|1|3||0003202|0|test|3|0|"+wrong)==null,"invalid live side");
        var opening=RoomState.Parse("1|ok|0|1|5||0004202|0|test|2|3|0");
        Check(opening!=null && opening.Side==0 && opening.CTBots==2 && opening.TBots==3,"valid opening team counts and live side");
        foreach (var bad in new[]{"1|5","-1|0","2|3|0|1","2|4|0","0|2147483647","one|3"})
            Check(RoomState.Parse("1|ok|0|1|5||0004202|0|test|"+bad)==null,"invalid team counts");
        var waiting=RoomState.Parse("0|等待房间|-1|0|0|||0|准备中");
        Check(waiting!=null && waiting.Arena==-1 && waiting.Plan==null,"desktop accepts waiting state");
        var invalidRelay=RoomState.Parse("1|ok|1|2|3|[A:1:4294967296:1]|0103121|1|test");
        Check(invalidRelay!=null && invalidRelay.Relay=="" && invalidRelay.Plan.Rotate,"discard invalid relay only");
        int i=0;
        foreach (var frame in new[]{null,"","WAIT","DENY",new string('a',1025),"0|x|1|2|3|||0","0|x|1|2|3|||0|a|b",
            "-1|x|1|2|3|||0|a","2147483648|x|1|2|3|||0|a","0|x|-2|2|3|||0|a","0|x|5|2|3|||0|a",
            "0|x|1|-1|3|||0|a","0|x|1|65|3|||0|a","0|x|1|2|-1|||0|a","0|x|1|2|65|||0|a",
            "0|x|1|2|3||0100321|0|a","0|x|1|2|3|||2|a","0|"+new string('x',81)+"|1|2|3|||0|a",
            "0|x|1|2|3|||0|"+new string('x',121)})
            Check(RoomState.Parse(frame)==null,"malformed desktop frame "+(++i));
    }
    static void CheckPlans()
    {
        const string marker="[CS2BOT:1:1:0:0:4:1:2:3]";
        var plain=new BotPlan { Count=4, Skill=1 };
        var standard=plain.Invite("");
        Check(!standard.Contains("[H4:") && Same(plain,BotPlan.Parse(standard)),"standard invitation round trip");
        Check(BotPlan.Parse("other text")==null && BotPlan.Parse(null)==null,"missing plan is not a bot invitation");
        string dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"slots-"+Guid.NewGuid().ToString("N"));
        var store=new SavedPlans(dir);
        try
        {
            Check(store.Read(0)==null,"empty slot");
            Reject<ArgumentOutOfRangeException>(()=>store.Read(-1),"negative slot");
            Reject<ArgumentOutOfRangeException>(()=>store.Write(5,plain),"slot above maximum");
            for(int mode=0;mode<5;mode++)
            {
                store.Write(mode,plain);
                Check(Same(plain,store.Read(mode)),"standard slot "+mode);
                foreach(bool rotate in new[]{false,true})
                {
                    var plan=new BotPlan { Enhanced=true, Mode=mode, Rotate=rotate, Arena=4-mode, Side=mode%2,
                        Count=mode+1, Skill=mode%4, Aim=mode%3, Nades=4-mode };
                    var invite=plan.Invite(Relay);
                    Check(Same(plan,BotPlan.Decode(plan.Code(),rotate)) && Same(plan,BotPlan.Parse(invite)) &&
                        Party.Parse(invite).Target==Relay && invite.Contains(BotPlan.Modes[mode]),
                        "code and invitation round trip mode "+mode+" rotate "+rotate);
                    store.Write(mode,plan);
                    var clone=plan.Clone();
                    clone.Count=0;
                    Reject<FormatException>(()=>store.Write(mode,clone),"reject invalid overwrite mode "+mode+" rotate "+rotate);
                    Check(Same(plan,new SavedPlans(dir).Read(mode)),"slot persists after rejected overwrite "+mode+" rotate "+rotate);
                }
            }
            Check(Directory.GetFiles(dir).Length==5,"all slots distinct with no staging files left behind");
            for(int i=0;i<5;i++) Check(store.Read(i).Mode==i && store.Read(i).Rotate,"independent saved mode "+i);
            int n=0;
            foreach (string line in new[]{"",new string('0',129),"10004123","1000412300","200041230","100041232",
                "100001230","1000a1230","010041230","000041231","10004123\n"})
            {
                File.WriteAllText(Path.Combine(dir,"plan0.txt"),line,Encoding.ASCII);
                Reject<FormatException>(()=>store.Read(0),"malformed preset "+(++n));
            }
            store.Write(0,plain);
            Check(Same(store.Read(0),plain),"corrupted slot can be replaced");
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                for(int i=0;i<5;i++) File.Delete(Path.Combine(dir,"plan"+i+".txt"));
                Directory.Delete(dir);
            }
        }
        int bad=0;
        foreach(string code in new[]{null,"","000410","00041000","5004100","0504100","0024100","0000100",
            "0006100","0004400","0004130","0004105","0004100\n","０００４１００"})
            Reject<FormatException>(()=>BotPlan.Decode(code,true),"invalid plan "+(++bad));
        foreach(string invitation in new[]{marker+" "+marker,marker+" [H4:5:1]",marker+" [H4:1:2]",
            marker+" [H4:3:0] [H4:2:1]",marker+" [H4:1:0",marker+new string(' ',32769),marker.Replace(":1:1:",":2:1:"),
            standard+"\n[H4:1:0]",standard+"\n[H4:0:1]"})
            Reject<FormatException>(()=>BotPlan.Parse(invitation),"invalid invitation "+(++bad));
    }
}
