using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hideout
{
    // This partial is linked into Tests.exe only. Use a real BotRun on a scratch tree
    // with a mock Steam launcher and the same frames the live plugin publishes.
    internal sealed partial class AppWindow
    {
        internal void TestRoom(BotRun runner, Action<bool,string> test,Action<string> render)
        {
            var original=run; var installed=install; var previous=plan;bool running=gameRunning;
            try
            {
                run=runner;install=BotInstall.Check(runner.Root);gameRunning=true;
                plan=BotPlan.Decode("1004202",false);initial=plan.Clone();
                ReceiveFrame(RoomState.Parse("0|等待队长|-1|0|0|||0|准备中"));
                test(!Connected && outbound==null,"Wait until the host has actually joined");
                ReceiveFrame(RoomState.Parse("0|正在自动开局|0|1|0|||0|队长进图|0|0"));
                test(Connected && outbound==null && initial!=null,"Server seed avoids a second start for solo host");
                ReceiveFrame(RoomState.Parse("0|切换地图中|0|1|0|||0||0|0|0"));
                test(outbound==null && initial!=null && !B("Setup").IsEnabled,"Mode reload does not queue a second start");
                foreach(string mode in new[]{"竞技","休闲"})
                {
                    string tip="请在练习中选择"+mode+"并重新开局";
                    ReceiveFrame(RoomState.Parse("0|"+tip+"|0|1|0|||0||0|0|0"));
                    test(outbound==null && initial!=null && !B("Setup").IsEnabled && T("TeamHint").Text.Contains(tip),
                        "Blocked reload surfaces correct practice selection for "+mode);
                }
                ReceiveFrame(RoomState.Parse("0|等待队长|0|2|0|||0|等待队长开始"));
                test(Connected && outbound=="1|start|1004202|0","Initial plan sent once");
                ReceiveFrame(RoomState.Parse("1|已应用开局|0|2|4|[A:1:12345678:992]|1004202|0|突围 1/10 · 2 人 · 4 机 · 0胜"));
                test(SameGame && outbound==null,"Live plan acknowledged");
                HudAdjust(0,1); HudAdjust(1,1); HudAction("tune");
                test(outbound=="2|tune|1005302|0","F8 adds fifth enemy and expert difficulty with no restart");
                ReceiveFrame(RoomState.Parse("1|已应用开局|0|2|4||1004202|0|等待"));
                test(outbound!=null && !B("Setup").IsEnabled,"Stale reply cannot confirm pending request");
                ReceiveFrame(RoomState.Parse("2|已应用调整|0|2|5|[A:1:12345678:992]|1005302|0|突围 1/10 · 2 人 · 5 机 · 0胜"));
                test(room.Bots==5 && room.Plan.Skill==3 && B("Setup").IsEnabled,"Live status follows server roster and expert level");
                string report=RoomDiagnostics();
                test(!report.Contains(run.Key) && !report.Contains("12345678") && report.Contains("5 机"),"Diagnostics omit key and relay");
                LiveInvitation();Show("Toast",false);render("live");
                HudAction("next");test(outbound=="3|next|1005302|0","Skip sends a single next request");
                ReceiveFrame(RoomState.Parse("3|已切换轮次|0|2|5||1005302|0|突围 2/10"));
                ReceiveFrame(RoomState.Parse("3|已应用开局|1|2|5||1105302|0|突围 1/10"));
                test(SameGame && plan.Arena==1,"Automatic map rotation syncs the UI");
                plan=BotPlan.Decode("0003211",false);
                ReceiveFrame(RoomState.Parse("4|已应用开局|0|1|3|[A:1:12345678:992]|0003211|0|竞技 · 我方 CT · 0∶1 · 第 2 回合|0|3|0"));
                HudAction("next");
                test(SameGame && outbound==null && T("TeamHint").Text.Contains("0∶1"),"Classic preserves score and never requests next");
                ReceiveFrame(RoomState.Parse("4|已应用开局|0|1|3|[A:1:12345678:992]|0003211|0|竞技 · 我方 T · 6∶6 · 第 13 回合|3|0|1"));
                test(SameGame && room.Plan.Side==0 && room.Side==1 && T("Matchup").Text.Contains("我方 T") &&
                    T("PlayHint").Text.Contains("选 T") && BotPlan.Parse(CurrentInvite(room.Relay)).Side==1,
                    "Halftime updates invitations and team display without changing the initial side");
                Show("Toast",false);render("halftime");
                HudAdjust(0,1);HudAction("tune");
                test(outbound=="5|tune|0004211|0","Halftime adjustment keeps the original plan side and current score");
                TestTeamControls(test,render);
            }
            finally {ClearLive();run=original;plan=previous;install=installed;gameRunning=running;UpdateState();}
        }
        void TestTeamControls(Action<bool,string> test,Action<string> render)
        {
            Action<string> click = key => B(key).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Func<bool> visible = () => Find<Grid>("LiveRoster")!=null && Find<Grid>("LiveRoster").Visibility==Visibility.Visible;
            ReceiveFrame(RoomState.Parse("5|已应用调整|0|1|4||0004211|0|竞技 · 我方 T · 6∶6 · 第 13 回合|4|0|1"));
            test(visible() && T("AllyTitle").Text.Contains("我方人机") && T("AllyTitle").Text.EndsWith(" T") &&
                T("AllyCount").Text=="0" && T("EnemyCount").Text=="4","Main panel shows actual bot counts after halftime");
            test(!B("AllyMinus").IsEnabled && B("AllyPlus").IsEnabled,"Solo human is not counted as a friendly bot");
            click("AllyPlus");
            test(outbound=="6|allyadd|0004211|0" && !B("EnemyPlus").IsEnabled && !B("AllyPlus").IsEnabled &&
                T("AllyCount").Text=="0","Add friendly T after halftime and wait for the real roster");
            click("EnemyPlus");
            test(outbound=="6|allyadd|0004211|0","Pending addition cannot be replaced");
            ReceiveFrame(RoomState.Parse("6|已加入|0|1|5||0004211|0|竞技 · 我方 T · 6∶6 · 第 13 回合|4|1|1"));
            test(T("AllyCount").Text=="1" && B("AllyMinus").IsEnabled,"Friendly T arrives");
            click("AllyMinus");test(outbound=="7|allysub|0004211|0","Remove friendly T");
            ReceiveFrame(RoomState.Parse("7|已减少|0|1|4||0004211|0|竞技 · 我方 T · 6∶6 · 第 13 回合|4|0|1"));
            click("EnemyMinus");test(outbound=="8|enemysub|0004211|0","Adjust enemy CT at halftime");
            ReceiveFrame(RoomState.Parse("8|已减少|0|1|3||0004211|0|竞技 · 我方 T · 6∶6 · 第 13 回合|3|0|1"));
            test(T("EnemyCount").Text=="3" && plan.Count==4,"Live count is independent of saved count");
            test(BotPlan.Parse(CurrentInvite("")).Count==3 && room.Plan.Count==4 && CurrentInvite("").Contains("对战 3 名 CT"),
                "Halftime invitations use live opponents without modifying the saved plan");
            click("EnemyPlus");test(outbound=="9|enemyadd|0004211|0","Restore enemy CT");
            string third="9|已开局|0|1|4||0004202|0|竞技 · 我方 CT · 0∶2 · 第 3 回合|0|4|0";
            plan=BotPlan.Decode("0004202",false);
            ReceiveFrame(RoomState.Parse(third));
            Show("Toast",false);render("solo");
            plan.Side=1; UpdateState();
            click("AllyPlus");test(outbound=="10|allyadd|0004202|0","Live CT takes priority over uncommitted side selection");
            plan.Side=0;
            ReceiveFrame(RoomState.Parse("10|已加入|0|1|5||0004202|0|竞技 · 我方 CT · 0∶2 · 第 3 回合|1|4|0"));
            test(T("AllyCount").Text=="1" && T("EnemyCount").Text=="4" && T("TeamHint").Text.Contains("0∶2"),
                "One CT ally joins without changing the opponents or score");
            Show("Toast",false);render("teammate");
            click("AllyMinus");test(outbound=="11|allysub|0004202|0","Remove friendly CT");
            foreach (var frame in new[]{"11|进行中|0|1|4||0004202|0|旧版","11|进行中|0|1|4||0004202|0|旧版|0|4",
                "11|切换地图中|0|1|4||0004202|0||0|4|0","11|突围|0|1|4||1004202|0|第一关|0|4|0"})
            {
                ReceiveFrame(RoomState.Parse(frame)); click("AllyPlus");
                test(!visible() && outbound==null,"No live team action while switching, restricted or using legacy frames");
            }
            ReceiveFrame(RoomState.Parse("11|已开局|0|1|5||0004202|1|竞技 · 我方 CT · 0∶2 · 第 3 回合|0|5|0"));
            click("NextMap");test(ModalVisible,"Map switch initially requires confirmation");
            ReceiveFrame(RoomState.Parse("11|正在自动开局|1|1|0|||0|准备中|0|0|0"));
            click("Do");HudAction("tune");
            test(!ModalVisible && outbound==null,"Map load cancels confirmation and rejects adjustments");
            ReceiveFrame(RoomState.Parse("11|已开局|1|1|8||0104202|1|竞技|8|0|1"));
            click("Do");
            test(outbound==null && CurrentInvite("").Contains("对战 8 名 CT") && BotPlan.Parse(CurrentInvite("")).Count==4,
                "New map ignores previous confirmation and exports compatible temporary counts");
            ReceiveFrame(RoomState.Parse("11|切换地图中|1|1|8||0104202|1|竞技|8|0|1"));HudAction("tune");
            test(outbound==null,"HUD cannot tune during a map transition");
            ReceiveFrame(RoomState.Parse(third));
            lastReceived=DateTime.UtcNow.AddSeconds(-10);UpdateState();click("AllyPlus");
            test(!Connected && !visible() && outbound==null,"Stale session cannot target previous allies");
        }
    }
    sealed class Verify : Desktop
    {
        string link, launch, copied;
        bool playing, failRun;
        public override bool GameOpen() { return playing; }
        protected override void StartPrivate(System.Diagnostics.ProcessStartInfo info)
        {
            if (failRun) throw new IOException("Mock startup failure");
            launch = info.FileName + " " + info.Arguments;
        }
        public override void Copy(string value) { copied = value; }
        public override void Open(string value) { link = value; }
        public override void Run(string exe, string cmd) { launch = exe + " -applaunch 730 +" + cmd; }
        public override bool FocusGame() { return true; }
        Grid grid;
        int passed;
        T Get<T>(string name) where T : FrameworkElement { return (T)grid.FindName(name); }
        void Click(string button) { Press(Get<Button>(button)); }
        void Press(Button btn) { btn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
        void Choose(int n) { Press((Button)Get<Grid>("Strip").Children[n]); }
        void Pick(string group, int n) { Press((Button)Get<UniformGrid>(group+"Choices").Children[n]); }
        string Read(string name) { return Get<TextBlock>(name).Text; }
        void Input(string content) { Get<TextBox>("Entry").Text = content; }
        void Check(bool ok, string test)
        {
            if (!ok) throw new Exception("TEST FAILED: " + test + " / " + Read("Status"));
            Console.WriteLine("PASS " + test); passed++;
        }
        static byte[] Png(FrameworkElement element, int w, int h)
        {
            var bitmap = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.Fill }, null, new Rect(0,0,w,h));
            bitmap.Render(drawing);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var memory = new MemoryStream()) { encoder.Save(memory); return memory.ToArray(); }
        }
        void Icon()
        {
            int[] sizes = {16,24,32,48,64,128,256};
            var data = new List<byte[]>();
            foreach (var s in sizes) data.Add(Png(Get<Viewbox>("Badge").Child as FrameworkElement,s,s));
            using (var writer = new BinaryWriter(File.Create("Hideout.ico")))
            {
                writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length);
                int pos = 6 + 16*sizes.Length;
                for (int i=0;i<sizes.Length;i++)
                {
                    writer.Write((byte)sizes[i]); writer.Write((byte)sizes[i]);
                    writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)32);
                    writer.Write(data[i].Length); writer.Write(pos); pos += data[i].Length;
                }
                foreach (var image in data) writer.Write(image);
            }
        }
        void Render(string name)
        {
            grid.InvalidateMeasure();
            foreach (var part in new[] {"Body","Extra","ModalTitle"}) Get<TextBlock>(part).InvalidateMeasure();
            Get<Grid>("Veil").InvalidateMeasure();
            grid.Measure(new Size(1140,760)); grid.Arrange(new Rect(0,0,1140,760)); grid.UpdateLayout();
            File.WriteAllBytes("screens/" + name + ".png", Png(grid,1140,760));
        }
        void Exercise()
        {
            Directory.CreateDirectory("screens");
            var app = new Application();
            var window = new AppWindow(this, false);
            grid = (Grid)((Viewbox)window.Content).Child;
            Render("bots"); Icon();
            var local = SteamScan.Read();
            var root = BotInstall.DirectoryFor(local.Cs2Exe);
            var settings = BotInstall.Check(root);
            Console.WriteLine("Local inspection: Mode={0} verified={1} profile={2} {3}",settings.State,settings.Verified,settings.Profile,settings.Problem);
            Check(Get<Grid>("BotPane").Visibility==Visibility.Visible, "Coop entry");
            Click("Enhanced");
            Check(Get<Grid>("LiveRoster").Visibility==Visibility.Collapsed && Read("PlayHint").Contains("我方人机"),
                "Before launch the panel explains when teammates can be added");
            Click("Profile"); Render("profiles");
            Check(Get<StackPanel>("Slots").Children.Count==4,"Three native bot profiles and automatic selection");
            Press((Button)Get<StackPanel>("Slots").Children[1]);
            Check(Read("MapState").Contains("简单") || !settings.Verified,"Selected profile");
            Click("Dismiss"); Click("Workshop"); Render("install"); Click("Dismiss");
            if (settings.Verified && settings.State == BotState.Normal && !SteamScan.Running("cs2"))
            {
                Click("Launch"); Render("consent");
                Check(Read("ModalTitle").Contains("私人对局") && launch==null, "Confirmation before any change");
                Click("Other"); Check(BotSession.Inspect(root)==BotState.Normal, "Cancel leaves original alone");
            }
            Pick("Arena",2); Pick("Side",1); Pick("Count",2); Pick("Aim",2); Pick("Grenade",3); Click("Setup");
            Check(copied.Contains("bot_aim head;bot_nades more") && copied.Contains("bot_join_team CT") && copied.Contains("bot_quota 3;"), "Applied selected advanced bot settings");
            Click("Message"); string preset=copied;
            Check(BotPlan.Parse(copied).Arena==2 && copied.Contains("de_inferno"),"Share selected plan");
            Click("Standard"); Pick("Level",1); Render("basic"); Click("Setup");
            Check(Read("TeamHint").Contains("练习 → 竞技"),"Basic setup selects competitive practice");
            Check(copied.Contains("bot_difficulty 1;") && !copied.Contains("bot_aim"),"Basic bot settings");
            Click("HideTab"); Click("Guest"); Click("Message"); Input(preset); Click("Do");
            Check(Read("ArenaName")==BotPlan.Maps[2] && Read("Matchup").Contains("3 名 CT") && Get<Grid>("BotPane").Visibility==Visibility.Visible, "Cross-tab human-readable invitation");
            Render("botguest");
            Click("Captain"); Click("Relay"); Input("[Client] steamid : [A:1:33333333:9010] (123456)"); Click("Do");
            Check(BotPlan.Parse(copied).Enhanced && Party.Parse(copied).Target == "[A:1:33333333:9010]", "Enhanced + direct address");
            Click("Guest"); Click("Message"); Input(copied); Click("Do"); Click("Other");
            Check(copied=="connect [A:1:33333333:9010]", "Direct address isolated"); Click("Dismiss");
            Click("Message"); Input(preset+"\n"+Map.Picks[0].Web); Click("Do");
            Check(Read("Status").Contains("同时包含"),"Mixed invitations rejected"); Click("Dismiss");
            Click("Captain"); Click("Help"); Render("bothelp"); Click("Dismiss");
            Click("Presets");Render("presets");
            Check(Get<StackPanel>("Slots").Children.Count==5,"Five profile slots");Click("Dismiss");
            for(int mode=1;mode<=4;++mode)
            {
                Pick("Mode",mode); Click("Message");
                Check(BotPlan.Parse(copied).Mode==mode && Read("PlayBadge")==BotPlan.Modes[mode],"Mode selection "+mode);
            }
            Click("Rotation"); Click("Message");
            Check(BotPlan.Parse(copied).Rotate,"Invite contains rotation flag");
            Click("Standard");Click("Message");
            Check(!BotPlan.Parse(copied).Rotate && BotPlan.Parse(copied).Mode==0,"Classic mode reset");
            TestRun(root,window);
            launch=null; link=null;
            Click("HideTab");
            Render("main");
            Check(Get<Grid>("Strip").Children.Count == 5, "Five workshop maps");
            if (local.Maps.ContainsKey("3336264890"))
                Check(Read("English") == "Dust 2 Hide and Seek" && Read("Ready") == "地图已下载", "Local default and availability");
            for (int i=0;i<5;i++)
            {
                Choose(i); var m = Map.Picks[i];
                Check(Read("English") == m.Title, "Map " + m.Title);
                Click("CopyName"); Check(copied == m.Title, "Copy search name");
                Click("CopyLink"); Check(copied == m.Web, "Copy workshop link");
                Click("Workshop"); Check(link == m.Steam, "Steam workshop URI");
                Click("Message"); Check(Party.Parse(copied).MapId == m.Id, "Host invitation");
            }
            Choose(0); Click("Message"); string ordinary = copied;
            Choose(1); Click("Guest"); Click("Message"); Input(ordinary); Click("Do");
            Check(Read("English") == Map.Picks[0].Title && Get<Grid>("Veil").Visibility == Visibility.Collapsed, "Import host share without address");
            Click("Captain"); Click("Relay"); Render("share");
            Click("Other"); Check(copied=="status", "Status helper");
            Input("[Client] steamid : [A:1:123456789:32145] (12345678)\r\nPlayerNameToOmit IP 10.0.0.1");
            Click("Do"); Check(copied.EndsWith("connect [A:1:123456789:32145]") && !copied.Contains("PlayerName") && !copied.Contains("10.0."), "Host relay only exports address");
            string invitation = copied;
            Choose(1); Click("Guest"); Click("Message"); Input(invitation); Click("Do");
            Render("connect");
            Check(Read("ModalTitle")=="连接好友的房间" && Read("English")==Map.Picks[0].Title, "Join relay matched with selected map");
            Click("Do");
            Check(copied == "connect [A:1:123456789:32145]", "Join relay command");
            if (local.SteamExe.Length > 0 && !SteamScan.Running("cs2"))
                Check(launch == local.SteamExe+" -applaunch 730 +"+copied, "Steam relay launch arguments");
            string lobby="steam://joinlobby/730/109775242600000001/76561198000000001";
            Click("Captain"); Click("Relay"); Input(lobby); Click("Do");
            Click("Guest"); Click("Relay"); Input(copied); Click("Do");
            Check(Read("ModalTitle") == "加入 Steam 大厅" && link != lobby, "Confirm before join");
            Click("Do"); Check(link == lobby, "Official joinlobby URI");
            Click("Friends"); Check(link=="steam://open/friends", "Friends URI");
            Click("Launch"); if (!SteamScan.Running("cs2")) Check(link=="steam://run/730", "CS2 URI");
            Click("Relay"); Input("steam://joinlobby/470/109775242600000001/76561198000000001\r\n+exec other; [A:1:1:99];exit"); Click("Do");
            Check(Read("ModalTitle")=="加入好友" && Read("Status").Contains("没有识别"), "Invalid app or injected commands rejected");
            Click("Dismiss"); Click("Custom"); Input("https://steamcommunity.com/sharedfiles/filedetails/?id=9999999999&l=english"); Click("Do");
            Check(Read("Place")=="自选地图","Custom workshop URL");
            Click("Help"); Render("help"); Click("Dismiss");
            Choose(1); Click("Relay"); Click("Dismiss"); Render("guest");
            Click("Captain"); Render("prop");
            Choose(0); Click("Quick"); Render("quick");
            if (local.Maps.ContainsKey(Map.Picks[0].Id))
            {
                Click("Do"); Check(copied=="map_workshop 3336264890","Local map command");
                if (local.SteamExe.Length > 0 && !SteamScan.Running("cs2"))
                    Check(launch == local.SteamExe+" -applaunch 730 +"+copied,"Local map launch arguments");
            }
            Console.WriteLine("ALL " + passed + " TESTS PASSED");
            window.Close(); app.Shutdown();
        }
        void TestRun(string actualRoot,AppWindow window)
        {
            // A nested source checkout plus the full CS2 plugin layout can exceed MAX_PATH.
            var temp = Path.Combine(Path.GetTempPath(),"h4-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            Directory.CreateDirectory(Path.Combine(temp,@"addons\counterstrikesharp\plugins"));
            var file = Path.Combine(temp,"gameinfo.gi");
            if (!string.IsNullOrEmpty(actualRoot) && BotSession.Inspect(actualRoot)==BotState.Normal)
                File.Copy(Path.Combine(actualRoot,"gameinfo.gi"),file);
            else File.WriteAllText(file,"GameInfo {\n FileSystem {\n SearchPaths {\n Game csgo\n Game core\n }\n }\n}\n");
            string before = Convert.ToBase64String(File.ReadAllBytes(file));
            var runner = new BotRun(this);
            Check(BotInstall.Check(temp).Verified,"Clean game directory needs no external plugin");
            runner.Start(temp,"MockSteam",0,BotPlan.Decode("0004202",false),1);
            Check(runner.Key.EndsWith("4b4100042020") && Bundle.Present(temp),"Seed plan and deployment receipt");
            Check(File.Exists(Path.Combine(temp,@"addons\counterstrikesharp\plugins\BotState\BotState.dll")) &&
                !File.Exists(Path.Combine(temp,"Panel.exe")) && !Directory.Exists(Path.Combine(temp,"cfg")),"Integrated runtime, no third-party panel or player config");
            Check(Stage.Present(temp) && runner.Key.Length==64 && launch.EndsWith("+map de_dust2"),"Mock staged session with selected map");
            Check(launch=="MockSteam -applaunch 730 -insecure -console +game_type 0 +game_mode 1 +map de_dust2",
                "Classic launches private competitive before loading Dust II");
            Check(BotSession.Inspect(temp)==BotState.Managed && runner.Active && !runner.Update(), "Steam launch pending");
            playing=true;
            Check(!runner.Update() && runner.SeenGame,"Wait for game exit");
            window.TestRoom(runner,Check,Render);
            Check(BotPlan.Parse(copied).Mode==1 && copied.EndsWith("connect [A:1:12345678:992]"),"Live invitation uses server plan");
            window.RunBookChecks(runner,Check,Render,()=>copied);
            try {runner.Stop(temp); Check(false,"Cannot change files during gameplay");} catch(InvalidOperationException){}
            playing=false;
            Check(runner.Update() && !runner.Active && Convert.ToBase64String(File.ReadAllBytes(file))==before, "Exit restores byte-identical config");
            Check(!Bundle.Present(temp) && !Stage.Present(temp) && runner.Key==null,"No private plugin or key after exit");
            runner.Start(temp,"MockSteam",2,BotPlan.Decode("1203202",false));
            Check(launch=="MockSteam -applaunch 730 -insecure -console +game_type 0 +game_mode 0 +map de_inferno",
                "Challenge keeps separate mode preset before map load");
            runner.Stop(temp);
            failRun=true;
            try {runner.Start(temp,"MockSteam");Check(false,"Bad start should throw");} catch(IOException){}
            Check(!runner.Active && Convert.ToBase64String(File.ReadAllBytes(file))==before,"Failed launch rolls back");
            Check(!Bundle.Present(temp) && !Stage.Present(temp),"Failed launch removes temporary plugin");
            failRun=false;
            File.Delete(file); Directory.Delete(Path.Combine(temp,@"addons\counterstrikesharp\plugins"));
            Directory.Delete(Path.Combine(temp,@"addons\counterstrikesharp"));
            Directory.Delete(Path.Combine(temp,"addons")); Directory.Delete(temp);
        }
        [STAThread]
        public static int Main()
        {
            try { new Verify().Exercise(); return 0; }
            catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
