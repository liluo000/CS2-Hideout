using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

[assembly: AssemblyTitle("藏猫行动 · CS2 好友联机")]
[assembly: AssemblyProduct("藏猫行动")]
[assembly: AssemblyVersion("4.1.3.0")]

namespace Hideout
{
    internal class Desktop
    {
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hWnd, int command);
        public virtual void Open(string url)
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        public virtual void Run(string exe, string command)
        {
            Process.Start(new ProcessStartInfo(exe, "-applaunch 730" + (command.Length == 0 ? "" : " +" + command))
            {
                UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(exe)
            });
        }
        public virtual void Copy(string text) { Clipboard.SetDataObject(text, true); }
        public virtual bool GameOpen() { return SteamScan.Running("cs2"); }
        public void PrivateLaunch(string steam,string map,bool competitive)
        {
            if (!BotPlan.Codes.Contains(map)) throw new ArgumentException("未知地图。");
            // Choose the preset before the map starts so CS2 loads the correct economy and equipment rules.
            StartPrivate(new ProcessStartInfo(steam, "-applaunch 730 -insecure -console +game_type 0 +game_mode " +
                (competitive ? "1" : "0") + " +map " + map)
            {
                UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(steam)
            });
        }
        protected virtual void StartPrivate(ProcessStartInfo info) { Process.Start(info); }
        public virtual bool FocusGame()
        {
            Process[] list = Process.GetProcessesByName("cs2");
            try
            {
                foreach (var p in list)
                {
                    var window = p.MainWindowHandle;
                    if (window == IntPtr.Zero) continue;
                    if (IsIconic(window)) ShowWindowAsync(window, 9);
                    if (SetForegroundWindow(window)) return true;
                }
            }
            finally { foreach (var p in list) p.Dispose(); }
            return false;
        }
    }

    internal sealed partial class AppWindow : Window
    {
        readonly Desktop os;
        readonly Grid page;
        readonly List<Button> thumbs = new List<Button>();
        readonly DispatcherTimer toastTimer = new DispatcherTimer();
        readonly DispatcherTimer monitor = new DispatcherTimer();
        SteamScan scan;
        Map selected;
        bool host = true, busy, gameRunning, steamRunning;
        bool closing;
        Action okay, alternative;
        IInputElement previousFocus;
        static readonly Brush Lemon = Paint("#E4FC53"), Pale = Paint("#AAB8CC"), Mint = Paint("#6EE1B3");
        static Brush Paint(string hex)
        {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze(); return b;
        }
        T Find<T>(string name) where T: FrameworkElement { return (T)page.FindName(name); }
        Button B(string name) { return Find<Button>(name); }
        TextBlock T(string name) { return Find<TextBlock>(name); }
        TextBox Entry { get { return Find<TextBox>("Entry"); } }
        void Bind(string name, Action action) { B(name).Click += delegate { Guard(action); }; }
        void Guard(Action action)
        {
            try { if (action != null) action(); }
            catch (FormatException e) { Note(e.Message); }
            catch (ExternalException) { Note("操作没有完成。请检查 Steam 和剪贴板，再试一次。"); }
            catch (Exception) { Note("操作没有完成。请确认 Steam 正常运行，或在联机帮助里查看操作方法。"); }
        }
        public AppWindow(Desktop system, bool live)
        {
            os = system;
            Title = "藏猫行动 4.1.3  ·  CS2 好友联机";
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Paint("#10151D");
            SizeToScreen();
            MinWidth = 760; MinHeight = 507;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0,
                GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(6),
                CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                page = (Grid)XamlReader.Load(stream);
            Content = new Viewbox { Stretch = Stretch.Uniform, Child = page };
            Find<Grid>("TitleBar").MouseLeftButtonDown += (s, e) => {
                if (e.ClickCount == 2) ToggleSize();
                else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            StateChanged += delegate { B("Max").Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922"; };
            KeyDown += (s,e) => {
                if (e.Key == Key.Escape && ModalVisible) { Dismiss(); e.Handled = true; }
                if (e.Key == Key.F5) Refresh(true);
            };
            Closed += delegate { closing = true; monitor.Stop(); toastTimer.Stop(); };
            toastTimer.Interval = TimeSpan.FromSeconds(3.8);
            toastTimer.Tick += delegate { Find<Border>("Toast").Visibility = Visibility.Collapsed; toastTimer.Stop(); };
            Bind("Quit", Close);
            Bind("Min", () => WindowState = WindowState.Minimized);
            Bind("Max", ToggleSize);
            Bind("Refresh", () => Refresh(true));
            Bind("Help", () => { if (bots) BotHelp(); else Help(); });
            Bind("Captain", () => Role(true));
            Bind("Guest", () => Role(false));
            Bind("Custom", ImportMap);
            Bind("CopyName", () => Copy(selected.Title, "已复制地图名，可以在 CS2 的工坊地图中查找。"));
            Bind("CopyLink", () => Copy(selected.Web, "已复制工坊链接。"));
            Bind("Workshop", () => { if (bots) BotDetails(); else Workshop(); });
            Bind("Web", () => os.Open(selected.Web));
            Bind("Launch", () => { if (bots && host && plan.Enhanced) BotLaunch(); else Launch(); });
            Bind("Friends", () => { os.Open("steam://open/friends"); Note("已请求打开 Steam 好友列表，也可直接用 CS2 右侧好友栏。"); });
            Bind("Message", () => {
                if (host) Copy(CurrentInvite(""), bots ? "已复制阵营、地图和人机设置，可发给队友。" : "已复制地图和组队说明。发给好友后，在 CS2 大厅邀请对方。");
                else Receive();
            });
            Bind("Relay", () => { if (!host) Receive(); else if (bots && Connected && room.Relay!="") LiveInvitation(); else Share(); });
            Bind("Quick", () => { if (bots) BotHelp(); else if (host) Quick(); else Help(); });
            Bind("Dismiss", Dismiss);
            Bind("Do", () => { if (okay != null) okay(); });
            Bind("Other", () => { if (alternative != null) alternative(); });
            MakeStrip();
            scan = SteamScan.Read();
            gameRunning = SteamScan.Running("cs2"); steamRunning = SteamScan.Running("steam");
            InitBots(live);
            InitLive(live);
            Choose(Map.Picks.FirstOrDefault(m => scan.Maps.ContainsKey(m.Id)) ?? Map.Picks[1]);
            Role(true);
            SwitchTab(true);
            if (live)
            {
                monitor.Interval = TimeSpan.FromSeconds(7);
                monitor.Tick += delegate { if (WindowState != WindowState.Minimized) Refresh(false); };
                monitor.Start();
                Activated += delegate { Refresh(false); };
            }
        }
        void SizeToScreen()
        {
            var screen = SystemParameters.WorkArea;
            var scale = Math.Min(1.10, Math.Min((screen.Height-36)/760, (screen.Width-36)/1140));
            Width = Math.Round(1140 * scale); Height = Math.Round(760 * scale);
        }
        void ToggleSize()
        {
            if (WindowState == WindowState.Maximized) { WindowState = WindowState.Normal; SizeToScreen(); }
            else WindowState = WindowState.Maximized;
        }
        void MakeStrip()
        {
            var strip = Find<Grid>("Strip");
            for (int i = 0; i < Map.Picks.Length; i++)
            {
                var item = Map.Picks[i];
                if (i > 0) strip.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                strip.ColumnDefinitions.Add(new ColumnDefinition());
                var btn = new Button { Name = "Map" + i, Padding = new Thickness(0), BorderThickness = new Thickness(2),
                    ToolTip = item.Title + "  ·  " + item.Mode, Tag = item };
                var stack = new StackPanel();
                var img = new Viewbox { Child = Art.Draw(item.Theme), Width = 110, Height = 53, Stretch = Stretch.UniformToFill,
                    Clip = new RectangleGeometry(new Rect(0,0,110,53), 6, 6) };
                stack.Children.Add(img);
                stack.Children.Add(new TextBlock { Text = item.Short, FontSize = 14, Margin = new Thickness(0,3,0,1),
                    HorizontalAlignment = HorizontalAlignment.Center, FontWeight = FontWeights.Bold });
                stack.Children.Add(new TextBlock { Text = item.Theme == "trinity" ? "经典 · 2–7 人" : item.Mode, FontSize = 11.5, Foreground = Pale,
                    HorizontalAlignment = HorizontalAlignment.Center, FontWeight = FontWeights.Normal });
                btn.Content = stack;
                btn.Click += delegate { Guard(() => Choose(item)); };
                Grid.SetColumn(btn, i * 2); strip.Children.Add(btn); thumbs.Add(btn);
                System.Windows.Automation.AutomationProperties.SetName(btn, (string)btn.ToolTip);
            }
        }
        void Choose(Map item)
        {
            selected = item;
            Find<Viewbox>("Hero").Child = Art.Draw(item.Theme);
            T("Mode").Text = item.Mode;
            T("Place").Text = item.Place;
            T("English").Text = item.Title; T("English").ToolTip = item.Title;
            T("Line1").Text = item.Line1; T("Line2").Text = item.Line2;
            B("Web").Content = item.Id + "  ↗";
            int index = Array.IndexOf(Map.Picks, item);
            T("MapCount").Text = index < 0 ? "CUSTOM" : "0" + (index+1) + " / 05";
            foreach (var button in thumbs)
            {
                bool active = button.Tag == item;
                button.Background = Paint(active ? "#252D33" : "#1A222E");
                button.BorderBrush = active ? Lemon : Paint("#28323F");
                button.Foreground = active ? Lemon : Brushes.White;
            }
            UpdateState();
        }
        void Role(bool captain)
        {
            host = captain;
            foreach (var name in new[] { "Captain", "Guest" })
            {
                bool active = (name == "Captain") == captain;
                B(name).Background = active ? Paint("#344151") : Brushes.Transparent;
                B(name).Foreground = active ? Brushes.White : Pale;
            }
            T("TeamTitle").Text = host ? "在大厅邀请好友" : "接受队长邀请";
            T("TeamHint").Text = host ? "从 CS2 右侧好友栏邀请，等大家进队后再开图。" : "在 CS2 大厅接受邀请，等队长开图即可。";
            B("Message").Content = host ? "复制组队消息" : "粘贴好友邀请";
            B("Message").ToolTip = host ? "复制地图链接和组队方式，自行发给好友" : "识别地图分享、Steam 大厅邀请或直连地址";
            T("PlayTitle").Text = host ? "选图开局" : "中途加入";
            T("PlayHint").Text = host ?
                "打开「开始游戏 → Steam创意工坊地图」，\n找到左侧地图，按提示选模式并开局。\n若有好友晚到，开局前请开启「公开组队」。" :
                "请队长在开图前开启「公开组队」。\n在 CS2 好友栏点队长，选「加入好友的游戏」。\n没有加入按钮时，请队长发来直连邀请。";
            B("Relay").Content = host ? "生成直连邀请  →" : "使用直连地址  →";
            B("Quick").Content = host ? "快速载图  ↗" : "联机排查  ↗";
            UpdateState();
        }
        async void Refresh(bool feedback)
        {
            if (busy || managing) return;
            busy = true;
            try
            {
                var snapshot = await Task.Run(() => Tuple.Create(SteamScan.Read(), SteamScan.Running("steam"), os.GameOpen()));
                if (closing || managing) return;
                scan = snapshot.Item1; steamRunning = snapshot.Item2; gameRunning = snapshot.Item3;
                string path = run.Active ? run.Root : BotInstall.DirectoryFor(scan.Cs2Exe);
                if (feedback || path != install.Root) install = BotInstall.Check(path);
                else install.State = BotSession.Inspect(path);
                if (selected.Theme == "custom") Choose(Map.Lookup(selected.Id, scan.Maps));
                else UpdateState();
                if (feedback) Note("检查完成，本机找到 " + scan.Maps.Count + " 张 CS2 工坊地图。");
            }
            catch (Exception) { if (feedback) Note("无法检查本机地图，仍可用 Steam 打开工坊。"); }
            finally { busy = false; }
        }
        void UpdateState()
        {
            bool hasGame = scan.Cs2Exe.Length > 0, hasSteam = scan.SteamExe.Length > 0;
            bool local = scan.Maps.ContainsKey(selected.Id);
            Find<System.Windows.Shapes.Ellipse>("SteamDot").Fill = steamRunning ? Mint : Pale;
            Find<System.Windows.Shapes.Ellipse>("GameDot").Fill = gameRunning || hasGame ? Mint : Pale;
            T("SteamInfo").Text = steamRunning ? "Steam 运行中" : hasSteam ? "Steam 未启动" : "未检测到 Steam";
            T("GameInfo").Text = gameRunning ? "CS2 运行中" : hasGame ? "CS2 已安装" : "未检测到 CS2";
            T("MapState").Text = local ? (selected.Theme == "custom" ? "按作者说明选择游戏模式" : "若需选择模式，请选「自定义」")
                : host ? "请在 Steam 订阅，等下载完成" : "可提前订阅，或进房时下载";
            T("MapState").Foreground = local ? Mint : Pale;
            T("Ready").Text = local ? "地图已下载" : host ? "准备地图" : "确认队长选的地图";
            B("Workshop").Content = local ? "查看工坊  ↗" : "去工坊订阅  ↗";
            T("LaunchText").Text = gameRunning ? "切回 CS2" : "启动 CS2";
            T("Foot").Text = host ? "队长需要保持在线，好友无需安装本工具。" : "由队长开图，加入好友时无需单独载图。";
            B("Workshop").ToolTip = "在 Steam 中查看并订阅这张地图";
            Show("Presets",bots);
            B("Guest").IsEnabled=!run.Active;
            if (bots) ShowBots();
            else if (install.State == BotState.Managed || install.State == BotState.External || install.State == BotState.Conflict || Leftovers)
            {
                T("Foot").Text = "请先处理增强配置，再启动工坊模式。";
                T("LaunchText").Text = "检查启动配置";
            }
            UpdateHud();
        }
        void Note(string message)
        {
            T("Status").Text = message;
            Find<Border>("Toast").Visibility = Visibility.Visible;
            toastTimer.Stop(); toastTimer.Start();
        }
        void Copy(string value, string hint) { os.Copy(value); Note(hint); }
        void Workshop()
        {
            try { os.Open(selected.Steam); Note("已请求打开 Steam 工坊。若未跳转，可点左下角的编号查看网页。"); }
            catch { os.Open(selected.Web); Note("已请求浏览器打开工坊网页。"); }
        }
        void Launch()
        {
            if (!NormalAllowed()) return;
            if (os.GameOpen())
            {
                if (!os.FocusGame()) Note("CS2 正在运行，请按 Alt + Tab 切回游戏。");
                return;
            }
            try { os.Open("steam://run/730"); }
            catch
            {
                if (scan.SteamExe.Length == 0) { Note("请先安装 Steam 并登录，再运行 CS2。"); return; }
                os.Run(scan.SteamExe, "");
            }
            Note("已请求 Steam 启动 CS2。请在游戏大厅完成组队。");
        }
    }
}
