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
            Func<string,string> text=k=>((TextBlock)card.FindName(k)).Text;
            var commands=new[]{"ctsub","ctadd","tsub","tadd","restart","clear"};
            Check(!h.Registered,"no hotkey before HWND");
            new WindowInteropHelper(first).EnsureHandle();
            var f8=h.Registered;
            Console.WriteLine("F8 available = "+f8);
            new WindowInteropHelper(second).EnsureHandle();
            var conflict=new Hud(second,delegate {},delegate {});
            Check(!conflict.Registered || (h.Shortcut=="F8" && conflict.Shortcut=="Ctrl+F8"),"second window selects a free fallback or manual mode");
            conflict.Dispose(); second.Close();
            h.Update("经典人机 · 炙热沙城 II", "竞技 · 我方 CT · 0∶2 · 第 3 回合\n难度用于后续生成的人机。",true,4,2,0,2,true);
            h.QuickState(0,4,true,true);
            h.QuickRules(-1,0);
            Check(button("ctadd").Foreground==card.Resources["accent"] && !button("ctsub").IsEnabled &&
                button("ctadd").IsEnabled,"Highlight the human side plus when solo");
            Save(card,"solo-hud");
            h.Update("经典人机 · 炙热沙城 II", "竞技 · 我方 CT · 0∶1 · 第 2 回合\n难度用于后续生成的人机。",true,4,3,1,3,true);
            h.QuickState(2,4,true,true);
            h.QuickRules(-1,0);
            Check(text("QuickHint").Contains("我方 CT") && button("ctadd").ToolTip.ToString().Contains("我方"),
                "Mark CT ally button for an active match");
            Check(!button("Next").IsEnabled && button("restart").Content.ToString()=="重开比赛",
                "classic cannot skip a round and labels full match reset");
            Press(button("Next"));
            Check(action=="" && button("Next").Visibility==Visibility.Collapsed && ((Border)card.FindName("Format")).Visibility==Visibility.Visible,
                "MR12 badge replaces dangerous next action");
            Save(card,"team");
            Check(card.ActualHeight<560,"720p panel height");
            var fit=typeof(Hud).GetMethod("Fit",BindingFlags.NonPublic|BindingFlags.Instance);
            var win=Field<Window>(h,"panel");
            foreach(double level in new[]{1.25,1.50,1.75,1.0})
            {
                var work=new Size(1280/level,720/level-48);
                double height=(double)fit.Invoke(h,new object[]{work});
                card.Measure(new Size(win.Width,Double.PositiveInfinity));
                Check(height<=work.Height && card.DesiredSize.Height<=work.Height && card.DesiredSize.Width<=win.Width &&
                    (level>1 || win.Width==348),"720p scaled work area "+level);
            }
            Check(text("CtCount")=="2" && text("TCount")=="4","actual team totals");
            foreach(var command in commands)
            {
                action="";
                if(command=="restart")
                {
                    Press(button(command));
                    Check(action=="" && button(command).Content.ToString().Contains("清空比分"),"Reset requires a second click");
                }
                Press(button(command));
                Check(button(command).IsEnabled && action==command,"live "+command);
            }
            Check(text("Status").Contains("0∶1") && button("ctadd").ToolTip.ToString().Contains("回执"),"room receipt hint");
            h.QuickState(0,12,true,true);
            Check(!button("ctsub").IsEnabled && button("tsub").IsEnabled && text("TCount")=="12","CT empty and two digit T count");
            h.QuickRules(-1,1);
            Check(text("QuickHint").Contains("我方 T") && button("tadd").ToolTip.ToString().Contains("我方") &&
                button("ctadd").ToolTip.ToString().Contains("敌方") && button("ctadd").Foreground!=card.Resources["accent"] &&
                button("tadd").Foreground==card.Resources["accent"],"Halftime moves team indicators to T");
            h.QuickState(1,0,true,true);
            Check(button("ctsub").IsEnabled && !button("tsub").IsEnabled,"T empty");
            h.QuickRules(0);
            Check(!button("ctadd").IsEnabled && button("tadd").IsEnabled,"Challenge protects CT humans");
            Check(text("QuickHint").Contains("我方 CT"),"Show current CT side when our team is locked");
            h.QuickRules(1);
            Check(button("ctadd").IsEnabled && !button("tadd").IsEnabled,"Challenge protects T humans");
            h.QuickRules(-1);
            h.QuickState(2,4,false,true);
            Check(!button("ctsub").IsEnabled && !button("ctadd").IsEnabled && !button("tsub").IsEnabled && !button("tadd").IsEnabled &&
                button("restart").IsEnabled && button("clear").IsEnabled,"mode locks team buttons only");
            h.QuickState(2,4,true,false);
            action="";Press(button("Apply"));
            Check(!button("Apply").IsEnabled && action=="","busy blocks repeated adjustments");
            h.Update("切换地图中","正在等待私房连接。",false,4,3,1,3,true,false);
            Press(button("Apply"));Press(button("Invite"));
            Check(action=="" && !button("Apply").IsEnabled && !button("Invite").IsEnabled &&
                !button("Apply").Content.ToString().Contains("复制"),"map load offers no stale copy or send action");
            foreach(var command in commands)
            {
                action="";Press(button(command));
                Check(!button(command).IsEnabled && action=="","busy blocks "+command);
            }
            h.QuickState(2,4,true,true);
            h.Update("双人突围", "突围 1/10",true,4,3,1,3,true,false);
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
            h.QuickState(-1,-1,true,true);
            Check(text("CtCount")=="—" && text("TCount")=="—" && text("QuickHint").Contains("复制"),"unknown counts and offline hint");
            foreach(var command in commands)
            {
                if(command=="ctsub" || command=="tsub" || command=="clear")
                {
                    Check(!button(command).IsEnabled,"No unsafe offline fallback "+command);
                    continue;
                }
                Press(button(command));
                Check(button(command).IsEnabled && action==command && button(command).ToolTip.ToString().Contains("复制"),"offline "+command);
            }
            Check(button("Apply").Content.ToString()=="复制调整指令","offline fallback");
            Check(!button("Next").IsEnabled,"offline no next");
            Check(!minus[0].IsEnabled && !minus[1].IsEnabled && !minus[2].IsEnabled && !minus[3].IsEnabled,"all lower bounds");
            Save(card,"offline");
            h.SetEnhanced(false);
            Check(((StackPanel)card.FindName("Rows")).Children[2].Visibility==Visibility.Collapsed,"basic hides aim");
            Save(card,"basic");
            h.SetEnhanced(true);
            Check(((StackPanel)card.FindName("Rows")).Children[3].Visibility==Visibility.Visible,"enhanced restores grenades");
            h.Update("工坊躲猫猫 · 指定房间的地图名很长很长很长很长很长","仅限房主操作。未连接私人服务器。欢迎回到主界面继续选择地图。超过两行的测试文本，不应影响其他操作内容。",false,6,6,6,6,false);
            Save(card,"guest");
            Check(((StackPanel)card.FindName("Settings")).Visibility==Visibility.Collapsed,"guest adjustments hidden");
            Check(!button("ctadd").IsEnabled && !button("clear").IsEnabled,"guest quick actions blocked");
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
