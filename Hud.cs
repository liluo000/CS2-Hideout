using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Hideout
{
    // Separate WPF tool window. No process hooks or game rendering integration.
    internal sealed class Hud : IDisposable
    {
        const int KeyId = 0x4C78, WM_HOTKEY = 0x0312;
        const uint NoRepeat = 0x4000, F8 = 0x77;
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr handle, int id);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr handle, int flag);
        [DllImport("user32.dll",CharSet=CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [StructLayout(LayoutKind.Sequential)] struct Area { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Area Display, Work; public uint Flags; }

        readonly Window dashboard;
        readonly Window panel;
        readonly Border content;
        readonly Action<int,int> adjust;
        readonly Action<string> send;
        readonly Button[] down = new Button[4], up = new Button[4];
        readonly TextBlock[] values = new TextBlock[4];
        readonly static string[] quickActions={"ctsub","ctadd","tsub","tadd","restart","clear"};
        readonly static string[] quickLabels={"CT 人机 −1","CT 人机 +1","T 人机 −1","T 人机 +1","重开比赛","清除己方人机并恢复方案"};
        bool connected, editable, teams, ready, classic;
        DateTime restartBy;
        int ctBots=-1, tBots=-1;
        readonly static string[] labels = {"方案敌人数","人机难度","瞄准偏好","投掷频率"};
        readonly static string[][] names = {
            new[] {"","1 人","2 人","3 人","4 人","5 人"},
            new[] {"简单","普通","困难","专家"},
            new[] {"混合","躯干","头部"},
            new[] {"关闭","较少","正常","较多","最多"}
        };
        HwndSource source;
        IntPtr attached, returnWindow;
        uint returnProcess;
        bool disposed, positioned;
        public bool Registered { get; private set; }
        public string Shortcut { get; private set; }
        public bool Visible { get {return !disposed && panel.IsVisible;} }
        public event Action Changed;
        void Notify(){if(Changed!=null)Changed();}

        public Hud(Window owner, Action<int,int> adjust, Action<string> send)
        {
            if (owner == null || adjust == null || send == null) throw new ArgumentNullException();
            this.dashboard=owner; this.adjust=adjust; this.send=send;
            content=(Border)XamlReader.Parse(Markup);
            // Do not set Window.Owner. A minimized owner would forcibly hide this panel.
            panel = new Window {
                Content=content, Title="藏猫行动 · 对局控制", WindowStyle=WindowStyle.None,
                AllowsTransparency=true, Background=Brushes.Transparent, ResizeMode=ResizeMode.NoResize,
                Topmost=true, ShowInTaskbar=true, Width=348, SizeToContent=SizeToContent.Height,
                WindowStartupLocation=WindowStartupLocation.Manual, UseLayoutRounding=true
            };
            Find<Grid>("Drag").MouseLeftButtonDown += (s,e) => {
                if (e.LeftButton==MouseButtonState.Pressed) {
                    try { panel.DragMove(); }
                    catch (InvalidOperationException) { }
                }
            };
            for (int i=0;i<4;i++) MakeRow(i);
            foreach(string name in quickActions)
            {
                string action=name;
                var key=Button(action);
                key.Click+=delegate { if (key.IsEnabled) Send(action); };
            }
            Button("CloseHud").Click += delegate { Hide(true); };
            Button("Apply").Click += delegate { if(Button("Apply").IsEnabled) Send("tune"); };
            Button("Next").Click += delegate { if(Button("Next").IsEnabled) Send("next"); };
            Button("Invite").Click += delegate { if(Button("Invite").IsEnabled) Send("invite"); };
            Button("Main").Click += delegate { Hide(false); Send("main"); };
            panel.PreviewKeyDown += (s,e) => {
                if (e.Key == Key.Escape) { e.Handled=true; Hide(true); }
            };
            panel.Closing += (s,e) => {
                if (!disposed) { e.Cancel=true; Hide(true); }
            };
            panel.IsVisibleChanged += delegate { if(!disposed) { restartBy=DateTime.MinValue; Notify(); } };
            owner.Closed += OwnerClosed;
            owner.SourceInitialized += Attach;
            if (new WindowInteropHelper(owner).Handle!=IntPtr.Zero) Attach(owner,EventArgs.Empty);
            Update("藏猫行动","等待房主开启私人房间。",false,5,2,0,2,false);
        }
        T Find<T>(string key) where T : FrameworkElement { return (T)content.FindName(key); }
        Button Button(string key) { return Find<Button>(key); }
        TextBlock Text(string key) { return Find<TextBlock>(key); }

        void Attach(object sender, EventArgs args)
        {
            if (disposed || source!=null) return;
            attached=new WindowInteropHelper(dashboard).Handle;
            if (attached==IntPtr.Zero) return;
            source=HwndSource.FromHwnd(attached);
            if (source==null) return;
            source.AddHook(Receive);
            if(RegisterHotKey(attached, KeyId, NoRepeat, F8)) Shortcut="F8";
            else if(RegisterHotKey(attached, KeyId, NoRepeat | 0x0002, F8)) Shortcut="Ctrl+F8";
            else Shortcut="";
            Registered=Shortcut.Length!=0;
            Text("HotKey").Text=Registered ? Shortcut : "Esc";
            Text("Footer").Text=Registered ? "Esc 收起    ·    独占全屏请改用无边框窗口" : "快捷键不可用，请从主面板打开    ·    Esc 收起";
            Notify();
        }
        IntPtr Receive(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (Registered && msg==WM_HOTKEY && wParam==new IntPtr(KeyId))
            {
                handled=true;
                dashboard.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(Toggle));
            }
            return IntPtr.Zero;
        }
        void OwnerClosed(object sender, EventArgs args) { Dispose(); }
        public void Dispose()
        {
            if (disposed) return;
            disposed=true;
            dashboard.Closed -= OwnerClosed;
            dashboard.SourceInitialized -= Attach;
            if (Registered) UnregisterHotKey(attached,KeyId);
            Registered=false;
            Shortcut="";
            if (source!=null && !source.IsDisposed) source.RemoveHook(Receive);
            source=null;
            if (!panel.Dispatcher.HasShutdownStarted) panel.Close();
        }

        void MakeRow(int index)
        {
            var row = new Grid { Height=37 };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var width in new[] { 36,94,36 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(width) });
            row.Children.Add(new TextBlock { Text=labels[index], Foreground=(Brush)content.Resources["muted"],
                FontWeight=FontWeights.DemiBold, VerticalAlignment=VerticalAlignment.Center });
            down[index]=Step(index,-1); up[index]=Step(index,1);
            values[index]=new TextBlock { HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center, FontSize=15, FontWeight=FontWeights.Bold };
            int col=1;
            foreach (var item in new FrameworkElement[]{down[index],values[index],up[index]})
            {
                Grid.SetColumn(item,col++); row.Children.Add(item);
            }
            Find<StackPanel>("Rows").Children.Add(row);
        }
        Button Step(int index,int delta)
        {
            var button=new Button { Content=delta>0 ? "+" : "−", FontFamily=new FontFamily("Segoe UI"),
                FontSize=19, FontWeight=FontWeights.SemiBold, Height=32,
                Style=(Style)content.Resources["button"] };
            string description=(delta>0 ? "增加" : "减少")+labels[index];
            AutomationProperties.SetName(button,description);
            button.Click += delegate {
                if (!button.IsEnabled || disposed) return;
                restartBy=DateTime.MinValue;
                try { adjust(index,delta); }
                catch (Exception) { Text("Status").Text="设置未能更新，请回主面板检查。"; }
            };
            return button;
        }
        void Send(string action)
        {
            if (disposed) return;
            if(action=="restart" && connected && classic && DateTime.UtcNow>=restartBy)
            {
                restartBy=DateTime.UtcNow.AddSeconds(4);
                RefreshQuick();
                return;
            }
            restartBy=DateTime.MinValue;
            try { send(action); }
            catch (Exception) { Text("Status").Text="操作未完成，请回主面板查看房间状态。"; }
        }
        public void Update(string title,string status,bool online,int count,int skill,int aim,int nades,bool enabled,bool competitive=true)
        {
            if (disposed) return;
            var mode=Text("Mode"); var line=Text("Status");
            mode.Text=String.IsNullOrWhiteSpace(title) ? "对局控制" : title;
            mode.ToolTip=mode.Text;
            line.Text=String.IsNullOrWhiteSpace(status) ? (online ? "已连接私人房间。" : "尚未连接房间。") : status;
            line.ToolTip=line.Text;
            Text("State").Text=online ? "已连接" : "未连接";
            Find<System.Windows.Shapes.Ellipse>("Led").Fill=(Brush)content.Resources[online ? "green" : "muted"];
            var settings=Find<StackPanel>("Settings");
            var show=enabled ? Visibility.Visible : Visibility.Collapsed;
            bool resized=settings.Visibility!=show;
            settings.Visibility=show;
            int[] current={ count,skill,aim,nades };
            for (int i=0;i<4;i++)
            {
                int min=i==0 ? 1 : 0, max=names[i].Length-1, value=Math.Max(min,Math.Min(max,current[i]));
                values[i].Text=names[i][value];
                down[i].IsEnabled=enabled && value>min;
                up[i].IsEnabled=enabled && value<max;
            }
            classic=competitive;
            Button("Next").Visibility=classic ? Visibility.Collapsed : Visibility.Visible;
            Find<Border>("Format").Visibility=classic ? Visibility.Visible : Visibility.Collapsed;
            connected=online; editable=enabled;
            RefreshQuick();
            if (resized && panel.IsVisible) Place();
        }
        int restrictedSide=-1, ourSide=-1;
        public void QuickRules(int side,int currentSide=-1)
        {
            int active=currentSide<0?side:currentSide;
            if(disposed || (restrictedSide==side && ourSide==active))return;
            restrictedSide=side; ourSide=active; RefreshQuick();
        }
        public void QuickState(int ct,int t,bool allowTeams,bool canSend)
        {
            if(disposed)return;
            ctBots=ct; tBots=t; teams=allowTeams; ready=canSend;
            RefreshQuick();
        }
        void RefreshQuick()
        {
            Button("Apply").Content=!ready ? "等待房间就绪" : connected ? "应用调整" : "复制调整指令";
            Button("Apply").IsEnabled=editable && ready;
            Button("Apply").ToolTip=!ready ? "房间就绪后才能应用调整" : connected ? "将调整发送给私人房间" : "在 CS2 控制台中粘贴并回车";
            Button("Invite").IsEnabled=ready;
            Button("Next").IsEnabled=!classic && connected && editable && ready;
            if(!classic || !connected || !editable || !ready || DateTime.UtcNow>=restartBy)
                restartBy=DateTime.MinValue;
            bool confirming=restartBy!=DateTime.MinValue;
            Button("restart").Content=confirming?"确认清空比分":classic?"重开比赛":"重开本轮";
            Text("CtCount").Text=ctBots<0 ? "—" : ctBots.ToString();
            Text("TCount").Text=tBots<0 ? "—" : tBots.ToString();
            string team=connected && ourSide>=0 ? (ourSide==0?"我方 CT":"我方 T")+"  ·  " : "";
            Text("QuickHint").Text=confirming ? "再次点击确认，4 秒后取消" : !ready ? team+"等待房间就绪" : !teams ? "当前玩法锁定分队" :
                connected ? team+(restrictedSide<0 ? "人机加减直接发送" : "当前玩法只调敌方") : "离线仅可复制加人和重开";
            for(int i=0;i<quickActions.Length;i++)
            {
                var button=Button(quickActions[i]);
                bool empty=(i==0 && ctBots==0) || (i==2 && tBots==0);
                bool unavailable=(!connected && (i==0 || i==2 || i==5)) || (connected && i<4 && i/2==restrictedSide);
                button.IsEnabled=editable && ready && (i>=4 || teams) && !empty && !unavailable;
                if(i==1 || i==3)
                {
                    if(connected && i/2==ourSide && restrictedSide<0)
                    {
                        button.Foreground=(Brush)content.Resources["accent"];
                        button.BorderBrush=(Brush)content.Resources["accentEdge"];
                    }
                    else
                    {
                        button.ClearValue(Control.ForegroundProperty);
                        button.ClearValue(Control.BorderBrushProperty);
                    }
                }
                var label=i==4 ? button.Content.ToString() : quickLabels[i];
                if(connected && i<4 && ourSide>=0)label=(i/2==ourSide ? "我方 " : "敌方 ")+label;
                AutomationProperties.SetName(button,label);
                button.ToolTip=!ready ? "等待房间就绪" : i<4 && !teams ? "当前玩法不支持单独调整队伍" :
                    unavailable ? (connected ? "本玩法锁定我方人数" : "此操作需要连接增强私房") :
                    empty ? "队内没有人机" : i==4 && classic && connected ? "重开比赛会清空双方比分，恢复开局阵营" :
                    label+(connected ? "，发送后请查看房间回执" : "，复制后在控制台粘贴并回车");
                ToolTipService.SetShowOnDisabled(button,true);
            }
        }
        public void SetEnhanced(bool enhanced)
        {
            if(disposed)return;
            var rows=Find<StackPanel>("Rows").Children;
            var vis=enhanced?Visibility.Visible:Visibility.Collapsed;
            if(rows[2].Visibility==vis)return;
            rows[2].Visibility=rows[3].Visibility=vis;
            if(panel.IsVisible) Place();
        }
        public void Toggle()
        {
            if (disposed || panel.Dispatcher.HasShutdownStarted) return;
            if (panel.IsVisible) { Hide(true); return; }
            var active=GetForegroundWindow();
            returnWindow=IntPtr.Zero;
            if (active!=IntPtr.Zero)
            {
                uint pid;
                GetWindowThreadProcessId(active,out pid);
                try
                {
                    using (var proc=Process.GetProcessById((int)pid))
                        if (active==attached || String.Equals(proc.ProcessName,"cs2",StringComparison.OrdinalIgnoreCase))
                        { returnWindow=active; returnProcess=pid; }
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
            Place();
            panel.Show(); panel.Activate();
            Keyboard.Focus(panel);
        }
        void Place()
        {
            Rect work=SystemParameters.WorkArea;
            var monitor=MonitorFromWindow(returnWindow!=IntPtr.Zero ? returnWindow : attached,2);
            var info=new MonitorInfo { Size=Marshal.SizeOf(typeof(MonitorInfo)) };
            if (monitor!=IntPtr.Zero && GetMonitorInfo(monitor,ref info) && source!=null &&
                !source.IsDisposed && source.CompositionTarget!=null)
            {
                var transform=source.CompositionTarget.TransformFromDevice;
                work=new Rect(transform.Transform(new Point(info.Work.Left,info.Work.Top)),
                    transform.Transform(new Point(info.Work.Right,info.Work.Bottom)));
            }
            double height=Fit(work.Size);
            if (!positioned || !work.Contains(new Point(panel.Left+panel.Width/2,panel.Top+25)))
            {
                panel.Left=work.Right-panel.Width-28;
                panel.Top=work.Top+Math.Max(15,(work.Height-height)/2);
            }
            panel.Left=Math.Max(work.Left,Math.Min(work.Right-panel.Width,panel.Left));
            panel.Top=Math.Max(work.Top,Math.Min(work.Bottom-height,panel.Top));
            positioned=true;
        }
        // Fit the full panel into a short work area, e.g. 720p with display scaling.
        double Fit(Size work)
        {
            content.Width=348;
            content.LayoutTransform=Transform.Identity;
            content.Measure(new Size(348,Double.PositiveInfinity));
            double height=content.DesiredSize.Height;
            double scale=Math.Min(1,Math.Min(work.Width/348,Math.Max(1,work.Height-10)/height));
            if(scale<1)content.LayoutTransform=new ScaleTransform(scale,scale);
            panel.Width=Math.Ceiling(348*scale);
            return Math.Ceiling(height*scale);
        }
        void Hide(bool restore)
        {
            if (!panel.IsVisible || disposed) return;
            bool focused=panel.IsActive;
            panel.Hide();
            uint pid;
            if (restore && focused && returnWindow!=IntPtr.Zero &&
                GetWindowThreadProcessId(returnWindow,out pid)!=0 && pid==returnProcess)
            {
                if (IsIconic(returnWindow)) ShowWindowAsync(returnWindow,9);
                SetForegroundWindow(returnWindow);
            }
            returnWindow=IntPtr.Zero;
        }

        const string Markup=@"<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='#FC101720' BorderBrush='#435065'
 BorderThickness='1' CornerRadius='16' TextElement.FontFamily='Microsoft YaHei UI'
 TextElement.FontSize='14' TextElement.Foreground='#F2F6FF' SnapsToDevicePixels='True'>
 <Border.Resources>
  <SolidColorBrush x:Key='muted' Color='#B4C2D5'/>
  <SolidColorBrush x:Key='green' Color='#6EE1B3'/>
  <Style TargetType='Button' x:Key='button'>
   <Setter Property='Cursor' Value='Hand'/><Setter Property='FontSize' Value='14'/>
   <Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='#EFF4FC'/>
   <Setter Property='Background' Value='#273342'/><Setter Property='BorderBrush' Value='#394758'/>
   <Setter Property='Template'>
    <Setter.Value>
     <ControlTemplate TargetType='Button'>
      <Grid>
       <Border CornerRadius='8' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Background='{TemplateBinding Background}'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
       </Border>
       <Border x:Name='Over' Background='Transparent' CornerRadius='8'/>
      </Grid>
      <ControlTemplate.Triggers>
       <Trigger Property='IsMouseOver' Value='True'><Setter Property='Background' TargetName='Over' Value='#23F0F6FF'/></Trigger>
       <Trigger Property='IsPressed' Value='True'><Setter Property='Background' TargetName='Over' Value='#42000000'/></Trigger>
       <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Over' Property='BorderThickness' Value='2'/><Setter TargetName='Over' Property='BorderBrush' Value='White'/></Trigger>
       <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.43'/></Trigger>
      </ControlTemplate.Triggers>
     </ControlTemplate>
    </Setter.Value>
   </Setter>
  </Style>
  <Style TargetType='Button' x:Key='teamStep' BasedOn='{StaticResource button}'>
   <Setter Property='FontFamily' Value='Segoe UI'/><Setter Property='FontSize' Value='18'/>
   <Setter Property='Width' Value='33'/><Setter Property='Height' Value='31'/>
  </Style>
  <SolidColorBrush x:Key='accentEdge' Color='#738844'/>
  <SolidColorBrush x:Key='accent' Color='#E4FC53'/>
  <Style TargetType='TextBlock' x:Key='teamLabel'>
   <Setter Property='VerticalAlignment' Value='Center'/><Setter Property='FontWeight' Value='Bold'/>
   <Setter Property='FontFamily' Value='Segoe UI'/><Setter Property='FontSize' Value='15'/>
  </Style>
 </Border.Resources>
 <StackPanel>
  <Border Background='#1A2431' CornerRadius='15,15,0,0'>
   <Grid x:Name='Drag' Height='50' Background='Transparent' ToolTip='按住标题栏拖动窗口'>
    <StackPanel Orientation='Horizontal' Margin='16,0,0,0' VerticalAlignment='Center' HorizontalAlignment='Left'>
     <Viewbox Width='30' Height='30'>
      <Canvas Width='48' Height='48'>
       <Rectangle Width='48' Height='48' RadiusX='13' RadiusY='13' Fill='#E4FC53'/>
       <Path Fill='#121823' Data='M8,25 L10,8 L19,15 Q24,14 29,15 L38,8 L40,25 C44,44 4,44 8,25Z'/>
       <Path Fill='#E4FC53' Data='M13,23 L21,25 L21,29 C17,29 14,28 13,23 M35,23 L27,25 L27,29 C31,29 34,28 35,23Z'/>
      </Canvas>
     </Viewbox>
     <TextBlock FontSize='17' FontWeight='Bold' Margin='10,0,0,0' VerticalAlignment='Center' Text='对局控制'/>
     <Border CornerRadius='5' BorderBrush='#516279' BorderThickness='1' Margin='9,0,0,0' VerticalAlignment='Center' Padding='6,2'>
      <TextBlock x:Name='HotKey' FontFamily='Bahnschrift' FontSize='12' Foreground='#D4DEEC' Text='F8'/>
     </Border>
    </StackPanel>
    <StackPanel Orientation='Horizontal' VerticalAlignment='Center' HorizontalAlignment='Right' Margin='0,0,52,0'>
     <Ellipse x:Name='Led' Width='7' Height='7' Margin='0,0,7,0' Fill='#6EE1B3'/>
     <TextBlock x:Name='State' Foreground='#DBE5F1' FontSize='12'/>
    </StackPanel>
    <Button x:Name='CloseHud' HorizontalAlignment='Right' Style='{StaticResource button}' Height='30' Width='30' Margin='0,0,11,0'
     Background='Transparent' BorderBrush='Transparent' FontFamily='Segoe MDL2 Assets' Content='&#xE8BB;' ToolTip='收起浮窗  Esc'/>
   </Grid>
  </Border>
  <StackPanel Margin='17,10,17,0'>
   <TextBlock x:Name='Mode' FontWeight='Bold' FontSize='17' TextTrimming='CharacterEllipsis'/>
   <TextBlock x:Name='Status' FontSize='13' Foreground='{StaticResource muted}' TextWrapping='Wrap'
    TextTrimming='CharacterEllipsis' LineStackingStrategy='BlockLineHeight' LineHeight='19' Height='38' Margin='0,4,0,0'/>
   <StackPanel x:Name='Settings'>
    <Border Height='1' Background='#344150' Margin='0,6,0,5'/>
    <StackPanel x:Name='Rows'/>
    <Grid Height='38' Margin='0,8,0,0'>
     <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='9'/><ColumnDefinition Width='113'/></Grid.ColumnDefinitions>
     <Button x:Name='Apply' Style='{StaticResource button}' Background='#E4FC53' BorderBrush='#E4FC53' Foreground='#13201F' FontSize='15' FontWeight='Bold'/>
     <Button x:Name='Next' Style='{StaticResource button}' Grid.Column='2' Content='下一关 / 轮'/>
     <Border x:Name='Format' Grid.Column='2' Background='#1A2A33' CornerRadius='8' ToolTip='每半场 12 回合，先赢 13 回合获胜。12∶12 平局，不加时。'>
      <TextBlock Text='竞技 · 先赢 13' Foreground='{StaticResource green}' VerticalAlignment='Center' HorizontalAlignment='Center' FontWeight='SemiBold'/>
     </Border>
    </Grid>
    <Border Height='1' Background='#344150' Margin='0,11,0,8'/>
    <Grid>
     <TextBlock FontSize='14' FontWeight='Bold' Text='常用指令'/>
     <TextBlock x:Name='QuickHint' FontSize='12' Foreground='#A8B7CC' HorizontalAlignment='Right' VerticalAlignment='Center'/>
    </Grid>
    <Grid Height='35' Margin='0,6,0,0'>
     <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='10'/><ColumnDefinition/></Grid.ColumnDefinitions>
     <Border Background='#1A2A3F' CornerRadius='8'>
      <Grid Margin='8,0,2,0'>
       <TextBlock Text='CT' Foreground='#8BC5FF' Style='{StaticResource teamLabel}'/>
       <TextBlock x:Name='CtCount' TextAlignment='Center' Width='30' HorizontalAlignment='Left' Margin='26,0,0,0' Style='{StaticResource teamLabel}'/>
       <StackPanel Orientation='Horizontal' HorizontalAlignment='Right'>
        <Button x:Name='ctsub' Content='−' Style='{StaticResource teamStep}'/>
        <Button x:Name='ctadd' Content='+' Margin='4,0,0,0' Style='{StaticResource teamStep}'/>
       </StackPanel>
      </Grid>
     </Border>
     <Border Grid.Column='2' Background='#302B22' CornerRadius='8'>
      <Grid Margin='8,0,2,0'>
       <TextBlock Text='T' Foreground='#F3C578' Style='{StaticResource teamLabel}'/>
       <TextBlock x:Name='TCount' TextAlignment='Center' Width='30' HorizontalAlignment='Left' Margin='26,0,0,0' Style='{StaticResource teamLabel}'/>
       <StackPanel Orientation='Horizontal' HorizontalAlignment='Right'>
        <Button x:Name='tsub' Content='−' Style='{StaticResource teamStep}'/>
        <Button x:Name='tadd' Content='+' Margin='4,0,0,0' Style='{StaticResource teamStep}'/>
       </StackPanel>
      </Grid>
     </Border>
    </Grid>
    <Grid Height='34' Margin='0,7,0,0'>
     <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='10'/><ColumnDefinition/></Grid.ColumnDefinitions>
     <Button x:Name='restart' Style='{StaticResource button}' Content='重开比赛'/>
     <Button x:Name='clear' Style='{StaticResource button}' Grid.Column='2' Content='恢复方案'/>
    </Grid>
   </StackPanel>
   <Grid Height='34' Margin='0,7,0,0'>
    <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='10'/><ColumnDefinition/></Grid.ColumnDefinitions>
    <Button x:Name='Invite' Style='{StaticResource button}' Background='#1A2431' Content='复制邀请'/>
    <Button x:Name='Main' Style='{StaticResource button}' Background='#1A2431' Grid.Column='2' Content='回主面板'/>
   </Grid>
   <TextBlock x:Name='Footer' VerticalAlignment='Center' Margin='0,8,0,10' HorizontalAlignment='Center'
     FontSize='12' Foreground='#A8B7CC' Text='Esc 收起    ·    独占全屏请改用无边框窗口'/>
  </StackPanel>
 </StackPanel>
</Border>";
    }
}
