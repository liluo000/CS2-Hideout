using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Hideout
{
    internal sealed partial class AppWindow
    {
        bool bots, closeOnExit, interactive;
        BotPlan plan = new BotPlan();
        BotInstall install;
        BotRun run;
        readonly DispatcherTimer watcher = new DispatcherTimer();
        readonly Dictionary<string,List<Button>> choices = new Dictionary<string,List<Button>>();

        string CurrentInvite(string address)
        {
            if(!bots)return selected.Invite(address);
            if(!RoomReady)return plan.Invite(address);
            var live=room.Plan.Clone();
            live.Side=room.Side;
            int opponents=room.HasLiveSide && live.Mode==0 ? (live.Side==0?room.TBots:room.CTBots) : -1;
            return live.Invite(address,opponents);
        }
        void Choice(string group, string[] names, Action<int> apply)
        {
            choices[group] = new List<Button>();
            var container = Find<UniformGrid>(group);
            for (int i=0; i<names.Length; ++i)
            {
                int value = i;
                var b = new Button { Content = names[i], Margin=new Thickness(4,0,4,0), Padding=new Thickness(1,0,1,0),
                    Name = group+i, FontSize = 14 };
                b.Click += delegate { apply(value); UpdateState(); };
                choices[group].Add(b); container.Children.Add(b);
            }
        }
        void ShowChoice(string group, int value)
        {
            int i=0;
            foreach (var b in choices[group])
            {
                bool on = i++ == value;
                b.Background = on ? Paint("#303C37") : Paint("#1B2532");
                b.BorderBrush = on ? Lemon : Paint("#324052");
                b.Foreground = on ? Lemon : Pale;
            }
        }
        void Show(string name, bool visible) { Find<FrameworkElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed; }
        void SwitchTab(bool practice)
        {
            bots = practice;
            foreach (string button in new[] { "BotTab","HideTab" })
            {
                bool on = (button == "BotTab") == bots;
                B(button).Background = on ? Paint("#303B35") : Brushes.Transparent;
                B(button).Foreground = on ? Lemon : Pale;
            }
            Show("MapsPane",!bots); Show("WorkshopFooter",!bots);
            Show("BotPane",bots); Show("BotFooter",bots);
            Role(host);
        }
        void InitBots(bool live)
        {
            interactive = live;
            run = new BotRun(os);
            install = BotInstall.Check(BotInstall.DirectoryFor(scan.Cs2Exe));
            plan.Enhanced = install.Verified;
            Find<Viewbox>("BotHero").Child = BotArt.Draw();
            Choice("ArenaChoices", new[] {"沙城 II","迷城","小镇","核子危机","远古遗迹"}, i => plan.Arena=i);
            Choice("SideChoices", new[] {"CT 防守","T 进攻"}, i => plan.Side=i);
            Choice("CountChoices", new[] {"1","2","3","4","5"}, i => plan.Count=i+1);
            Choice("LevelChoices", BotPlan.Skills, i => plan.Skill=i);
            Choice("AimChoices", BotPlan.Aims, i => plan.Aim=i);
            Choice("GrenadeChoices", BotPlan.Grenades, i => plan.Nades=i);
            Bind("HideTab", () => SwitchTab(false)); Bind("BotTab", () => SwitchTab(true));
            Bind("Standard", () => { plan.Enhanced=false;plan.Mode=0;plan.Rotate=false; UpdateState(); });
            Bind("Enhanced", () => { plan.Enhanced=true; UpdateState(); });
            Bind("ModStatus", BotDetails);
            Bind("Commands",CommandBook);
            Bind("Profile",Profiles);
            Bind("Setup", () => {
                if (!host) { Receive(); return; }
                if(Connected) {
                    if(SameGame) SendPlan("tune",plan); else ConfirmStart(plan.Clone(),"start");
                    return;
                }
                if(run.Active || plan.Mode!=0 || plan.Rotate){BotHelp();return;}
                string hint = plan.Enhanced && install.State != BotState.Managed && install.State != BotState.External
                    ? "已复制。启动增强私房后会自动开局，无需重复粘贴。"
                    : "已复制。进入「练习 → 竞技」，选好阵营后按 ~ 粘贴并回车。比赛将从零开始。";
                Copy(plan.Command(), hint);
            });
            if (!live) return;
            watcher.Interval = TimeSpan.FromSeconds(2);
            watcher.Tick += delegate {
                if(managing)return;
                if(!run.Active) {watcher.Stop();return;}
                bool seen=run.SeenGame;
                if(run.ShouldRestore()) RestoreRoom(false);
                else if(!seen && run.SeenGame) InspectMod();
            };
            Closing += (s,e) => {
                if(managing) {e.Cancel=true;return;}
                if(!run.Active)return;
                e.Cancel=true;
                // Steam can spend some time preparing the launch before the
                // CS2 process appears. Closing must honor the same grace period
                // as the regular session watcher.
                if(!run.ShouldRestore())
                {
                    closeOnExit=true; watcher.Start(); WindowState=WindowState.Minimized;
                    return;
                }
                RestoreRoom(true);
            };
            StateChanged += delegate { if (WindowState != WindowState.Minimized) closeOnExit=false; };
            if (install.State == BotState.Managed || Leftovers)
                Loaded += delegate { BotDetails(); };
        }
        void ShowBots()
        {
            bool plus = plan.Enhanced;
            bool owned = install.State == BotState.Managed || Leftovers;
            bool external = install.State == BotState.External;
            bool blocked = install.State == BotState.Conflict || external || owned;
            bool modHost = host && plus;
            B("Standard").Background = plus ? Brushes.Transparent : Paint("#344151");
            B("Enhanced").Background = !plus ? Brushes.Transparent : Paint("#344151");
            B("Standard").Foreground = plus ? Pale : Brushes.White;
            B("Enhanced").Foreground = !plus ? Pale : Brushes.White;
            T("ArenaName").Text = BotPlan.Maps[plan.Arena];
            T("ArenaCode").Text = BotPlan.Codes[plan.Arena];
            T("Tuning").Text = "人机难度";
            Show("LevelChoices",true); Show("BasicNote",!plus);Show("AimCaption",plus);
            Find<UniformGrid>("LevelChoices").Margin=new Thickness(89,0,plus?281:-4,0);
            Show("AimChoices",plus); Show("GrenadeChoices",plus); Show("UtilLabel",plus);
            ShowChoice("ArenaChoices",plan.Arena); ShowChoice("SideChoices",plan.Side);
            ShowChoice("CountChoices",plan.Count-1); ShowChoice("LevelChoices",plan.Skill);
            ShowChoice("AimChoices",plan.Aim); ShowChoice("GrenadeChoices",plan.Nades);
            int side=SameGame ? room.Side : plan.Side;
            string team = BotPlan.Teams[side];
            T("Matchup").Text = "我方 " + team + "    vs    " + (plan.Mode==1 || plan.Mode==3 ? "起始 " : "") + plan.Count + " 名 " + BotPlan.Teams[1-side] + " 人机";
            T("ApplyNote").Text = host ? "选好阵营后按 ~ 粘贴并回车，比分将清零。" : "进图按 M 选 " + team + "。开局指令只需队长执行。";
            B("Setup").Content = host ? "复制开局指令" : "导入队长邀请";
            B("Setup").ToolTip = host ? plan.Command() : "粘贴队长发来的人机设置或房间邀请";
            T("Ready").Text = host ? (plus ? "准备增强人机" : "准备练习房") : "和队长同队";
            T("MapState").Foreground = Pale;
            T("MapState").Text = host ? (plus ? (install.Verified ? "已内置 v1.4.10 · "+ ProfileName +"档" : "需检查本机增强组件") :
                "使用 CS2 自带的练习模式") : "按 M 选择 " + team + "，等待队长开局";
            if (modHost && install.Verified) T("MapState").Foreground = Mint;
            B("Workshop").Content = "检查配置";
            B("Workshop").ToolTip = "检查 Bot Improver 组件、当前模式和恢复状态";
            T("TeamTitle").Text = host ? (plus ? "启动私人练习" : "大厅邀请好友") : "加入队长房间";
            T("TeamHint").Text = host ? (plus ? "进图后自动开局，单人也能玩。" : "先邀请好友进队，再从「练习 → 竞技」选图。") :
                (plus ? "等队长发来直连邀请，粘贴后确认加入。" : "从大厅接受邀请，或使用队长发的直连地址。");
            T("LaunchText").Text = gameRunning ? "切回 CS2" : (modHost ? "启动增强人机" : "启动 CS2");
            if (modHost && !gameRunning && !install.Verified) T("LaunchText").Text = "查看增强组件";
            if (modHost && gameRunning && !owned && !external) T("LaunchText").Text = "查看重启说明";
            T("PlayTitle").Text = host ? "应用设置并开局" : "进入对局";
            T("PlayHint").Text = host ? (plus ?
                "在私人练习图里执行左侧开局指令，然后输入\nstatus。用下方按钮生成直连邀请发给好友。\n大家选 " + team + "。退出 CS2 后将自动恢复加载配置。" :
                "大家进图后都选 " + team + "。队长在控制台粘贴左侧\n开局指令并回车。若有朋友晚到，可在开图前\n开启「公开组队」，让好友从列表加入。") :
                "进图选择 " + team + "。若未能自动加入，请打开控制台，\n粘贴队长发来的 connect 命令并回车。\n只有设置没有地址时，向队长要直连邀请。";
            B("Message").ToolTip = host ? "复制人机参数与地图，尚未包含本局地址" : "接收人机方案、直连地址或现成的 Steam 大厅邀请";
            B("Quick").Content = "人机帮助  ↗";
            B("ModStatus").Content = install.Verified ? "内置人机   /   已就绪" : "内置人机   /   检查";
            B("ModStatus").Foreground = Pale;
            B("Commands").IsEnabled=host;
            B("Profile").Content=plus && install.Verified ? "档案 · "+ProfileName : "人机档案";
            B("Profile").IsEnabled=host && plus;
            T("Foot").Text = plus ? "仅限私人对局。退出 CS2 后自动恢复配置。" : "队长须保持在线。基础模式沿用本机已有的练习配置。";
            if (blocked)
            {
                string label = owned ? (gameRunning ? "增强配置生效 · 进图验证" : "待恢复启动配置") :
                    external ? "外部配置已启用" : "配置需要检查";
                T("MapState").Text = label;
                T("MapState").Foreground = Lemon;
                B("Workshop").Content = owned && !gameRunning ? "恢复配置" : "查看详情";
                B("ModStatus").Content = "内置人机   /   " + label;
                B("ModStatus").Foreground = Lemon;
                if (!modHost || !gameRunning) T("LaunchText").Text = "检查启动配置";
                if (!modHost) T("Foot").Text = "切换到其他模式前，请退出游戏并检查启动配置。";
                if (owned && run.Active && !gameRunning)
                {
                    T("MapState").Text = "已请求 Steam 启动";
                    T("LaunchText").Text = "等待游戏启动…";
                }
            }
            ShowLive();
        }
        void BotHelp()
        {
            Dialog(BotPlan.Modes[plan.Mode]+" · 组队指南",
                HelpLines[plan.Mode]+((plan.Mode==1 || plan.Mode==3)?"\n击杀额外奖励 $500。在聊天框输入 !heal 回 40 血（$1000），!armor 补甲（$1500），!rescue 救一名队友（$2000，每轮一次）。":"")+
                (plan.Mode==0?"\n增强私房进图后，点左下「我方人机」的 ＋ 添加队友。下半场换边后，这里会跟随你的阵营。":"")+
                "\n\n基础人机\n队长在大厅邀请好友，进入「练习 → 竞技」。大家按 M 选同一边，队长按 ~ 粘贴开局指令。\n\n增强私房\n退出 CS2 后从这里启动，单人也能开局。若停在选边界面，按 M 选择我方。F8 可增减人机或调难度，重开比赛会清空比分。建议用全屏窗口。复制直连邀请给好友，若无地址，输入 status 手动生成。",
                "若进图后仍未连接，输入 bot_aim 检查插件是否生效。若提示未知命令，请退出并检查组件。增强仅用于私房，退出 CS2 并确认恢复后再正常启动。",
                false, "知道了", Dismiss, "查看项目说明  ↗", () => os.Open(BotInstall.Docs));
        }
        void InspectMod()
        {
            gameRunning=os.GameOpen();
            install=BotInstall.Check(run.Active ? run.Root : BotInstall.DirectoryFor(scan.Cs2Exe));
            UpdateState();
        }
        bool NormalAllowed()
        {
            var state = BotSession.Inspect(run.Active ? run.Root : BotInstall.DirectoryFor(scan.Cs2Exe));
            if (!run.Active && !Stage.Present(BotInstall.DirectoryFor(scan.Cs2Exe)) && !Bundle.Present(BotInstall.DirectoryFor(scan.Cs2Exe)) && (state == BotState.Normal || state == BotState.Missing)) return true;
            BotDetails(); return false;
        }
        void BotDetails()
        {
            InspectMod();
            if(run.Active && gameRunning)
            {
                string diagnostic=RoomDiagnostics();
                Dialog("私房状态",diagnostic,
                    "进图后最多重试三次。若仍无对手，按 M 选我方后按 F8 恢复方案。退出 CS2 后会恢复启动前的文件。",
                    false,"知道了",Dismiss,"复制诊断",()=>Copy(diagnostic,"已复制私房状态，不含玩家信息、连接地址或密钥。"));
                return;
            }
            if (install.State == BotState.Managed || Leftovers)
            {
                Dialog("临时增强配置", gameRunning ?
                    "要切回普通模式，请完全退出 CS2。私房可按 F8 检查连接状态。" :
                    "检测到启动备份或临时私房插件。若游戏仍在启动，请等待启动完成。若已取消启动或上次异常退出，可恢复原配置并清理临时插件。",
                    "备份在游戏 csgo 目录下，文件名为 " + BotSession.BackupName + "。恢复时会核对内容，若期间有其他程序改过配置，将保留文件并提示。",
                    false, gameRunning ? "知道了" : "恢复启动前配置", () => {
                        if (gameRunning) { Dismiss(); return; }
                        if (!interactive) return;
                        RestoreRoom(false);
                    }, "返回", Dismiss);
            }
            else if (install.State == BotState.External || install.State == BotState.Conflict)
            {
                Dialog("请检查已有的游戏配置",install.State == BotState.External ?
                    "检查到游戏已配置外部加载项。请继续用原面板管理它。回到普通模式前，请退出游戏并用原面板切回联机模式。" :
                    "当前 gameinfo.gi 无法识别，或启动后被其他程序修改。已停止自动覆盖。请完全退出游戏，保存当前文件和备份，再核对差异或在 Steam 中验证游戏文件。",
                    "恢复配置仅撤销本工具的改动，不会覆盖你自己的面板设置。", false,
                    "返回", Dismiss, "项目说明  ↗", () => os.Open(BotInstall.Docs));
            }
            else if (!install.Verified)
            {
                Dialog("增强组件检查",install.Problem,
                    "增强包已随程序提供。确认 Steam 和 CS2 安装位置后按 F5 重新检查。",false,
                    "使用基础模式", () => { Dismiss(); plan.Enhanced=false;plan.Mode=0;plan.Rotate=false; SwitchTab(true); },
                    "返回", Dismiss);
            }
            else
            {
                Dialog("内置增强组件", "CS2-Bot-Improver v1.4.10  ·  ed0ard 与贡献者\n本次使用"+ProfileName+"档。内置移动与战术、瞄准、投掷、购买、饰品及伤害报告。所需框架和私房插件随程序提供。\n\n启动时核对文件。已有配置会保留，无法兼容的框架会提示冲突。无需另开其他面板。",
                    "仅供私人房间使用。CS2 更新可能影响插件兼容性，进图后按 F8 查看连接。", false,
                    "知道了", Dismiss,"项目说明  ↗",()=>os.Open(BotInstall.Docs));
            }
        }
        void BotLaunch()
        {
            InspectMod();
            if (gameRunning && (install.State == BotState.Managed || install.State == BotState.External))
            {
                if (!os.FocusGame()) Note("请用 Alt + Tab 切回游戏。"); return;
            }
            if (!install.Verified || install.State != BotState.Normal || run.Active || Leftovers) { BotDetails(); return; }
            if (gameRunning)
            {
                Dialog("需要重启 CS2","请保存当前进度并完全退出游戏，再点「启动增强人机」。切换加载路径后才能使用 Bot Improver。",
                    "本工具不会替你结束游戏进程。",false,"知道了",Dismiss,"切回 CS2",() => { Dismiss(); os.FocusGame(); });
                return;
            }
            string root=install.Root;
            Dialog("启动好友私人对局",
                BotPlan.Modes[plan.Mode]+"  ·  "+BotPlan.Maps[plan.Arena]+"  ·  "+plan.Count+" 名人机\n\n将备份 gameinfo.gi，临时加载内置人机（"+ProfileName+"档）、Metamod 和私房插件。通过 Steam 使用 -insecure -console 启动。进图后自动分队，单人也能开局。\n\n" +
                "此模式会加载本机现有第三方插件。只用于私人练习，不能参加官匹、FACEIT 等公开对局。不要同时运行原面板。",
                "启动中或游戏运行时关闭面板会最小化，完全退出 CS2 后自动恢复。等待启动超过 3 分钟会自动恢复。若异常中断，请重新打开本工具检查备份。",
                false,"确认并启动", () => {
                    if (!interactive) { Note("测试模式，未启动。"); return; }
                    InspectMod();
                    if (root != install.Root || !install.Verified || install.State != BotState.Normal) { BotDetails(); return; }
                    StartRoom(root);
                }, "取消", Dismiss);
        }
        void Problem(string title, Exception err)
        {
            Dialog(title,err.Message,"请退出游戏和其他面板，检查配置状态后再尝试。", false,
                "检查配置",BotDetails,"返回",Dismiss);
        }
    }
}
