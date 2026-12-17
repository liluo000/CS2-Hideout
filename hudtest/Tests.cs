using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hideout;

class Tests
{
    static int n;
    static void Check(bool b, string msg)
    {
        if (!b) throw new Exception("FAILED "+msg);
        ++n;
        Console.WriteLine("PASS "+msg);
    }
    static T Field<T>(Hud h, string name)
    {
        return (T)typeof(Hud).GetField(name, BindingFlags.NonPublic|BindingFlags.Instance).GetValue(h);
    }
    static void Press(Button b)
    {
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
    static void Save(Border panel, string output)
    {
        panel.InvalidateMeasure(); panel.Measure(new Size(348,Double.PositiveInfinity));
        panel.Arrange(new Rect(0,0,348,panel.DesiredSize.Height));
        panel.UpdateLayout();
        Console.WriteLine(output+" "+panel.RenderSize);
        var target=new RenderTargetBitmap(348,(int)Math.Ceiling(panel.ActualHeight),96,96,PixelFormats.Pbgra32);
        target.Render(panel);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(target));
        using (var f=File.Create(output+".png")) { png.Save(f); }
    }
    [STAThread]
    static int Main()
    {
        try
        {
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            var first=new Window {ShowInTaskbar=false};
            var second=new Window {ShowInTaskbar=false};
            var third=new Window {ShowInTaskbar=false};
            string action="";
            int op=-1, amount=0;
            var h=new Hud(first,(i,d)=>{op=i;amount=d;},a=>action=a);
            var card=Field<Border>(h,"content");
            Func<string,Button> button=k=>(Button)card.FindName(k);
            Check(!h.Registered,"no hotkey before HWND");
            new WindowInteropHelper(first).EnsureHandle();
            var f8=h.Registered;
            Console.WriteLine("F8 available = "+f8);
            new WindowInteropHelper(second).EnsureHandle();
            var conflict=new Hud(second,delegate {},delegate {});
            Check(!conflict.Registered || (h.Shortcut=="F8" && conflict.Shortcut=="Ctrl+F8"),"second window selects a free fallback or manual mode");
            conflict.Dispose(); second.Close();
            h.Update("双人突围 · 炙热沙城 II", "第 3 关   ·   战术烟雾   ·   队伍 2 人\n敌方 4 人，击败精英解锁下一关。",true,4,3,1,3,true);
            Save(card,"team");
            Check(button("Apply").IsEnabled && button("Next").IsEnabled,"live actions enabled");
            var plus=Field<Button[]>(h,"up");
            var minus=Field<Button[]>(h,"down");
            Check(!plus[1].IsEnabled,"skill boundary");
            Press(plus[0]); Check(op==0&&amount==1,"enemy increment");
            Press(minus[3]); Check(op==3&&amount==-1,"grenade decrement");
            Press(button("Apply")); Check(action=="tune","apply action");
            Press(button("Next")); Check(action=="next","next action");
            Press(button("Invite")); Check(action=="invite","invite action");
            Press(button("Main")); Check(action=="main","main action");
            h.Update("人机练习 · 荒漠迷城","尚未连接私人房间。可复制调整指令，在游戏控制台里粘贴后回车。",false,1,0,0,0,true);
            Check(button("Apply").Content.ToString()=="复制调整指令","offline fallback");
            Check(!button("Next").IsEnabled,"offline no next");
            Check(!minus[0].IsEnabled && !minus[1].IsEnabled && !minus[2].IsEnabled && !minus[3].IsEnabled,"all lower bounds");
            Save(card,"offline");
            h.SetEnhanced(false);
            Check(((StackPanel)card.FindName("Rows")).Children[2].Visibility==Visibility.Collapsed,"basic hides aim");
            h.SetEnhanced(true);
            Check(((StackPanel)card.FindName("Rows")).Children[3].Visibility==Visibility.Visible,"enhanced restores grenades");
            h.Update("工坊躲猫猫 · 指定房间的地图名很长很长很长很长很长","仅限房主操作。未连接私人服务器。欢迎回到主界面继续选择地图。超过两行的测试文本，不应影响其他操作内容。",false,6,6,6,6,false);
            Save(card,"guest");
            Check(((StackPanel)card.FindName("Settings")).Visibility==Visibility.Collapsed,"guest adjustments hidden");
            Check(button("Invite").IsEnabled,"guest invite");
            h.Dispose(); h.Dispose(); first.Close();
            Check(!h.Registered,"idempotent unregister");
            new WindowInteropHelper(third).EnsureHandle();
            var again=new Hud(third,delegate{},delegate{});
            Check(again.Registered==f8,"key can be registered after release");
            third.Close();
            Check(!again.Registered,"owner closure releases hotkey");
            app.Shutdown();
            Console.WriteLine("Passed "+n+" HUD checks");
            return 0;
        }
        catch(Exception e) {Console.Error.WriteLine(e);return 1;}
    }
}
