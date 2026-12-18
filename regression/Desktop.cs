using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.IO;
namespace Hideout {
  internal sealed partial class AppWindow {
    internal void PendingClose(Fake sys){
      if(new System.Windows.Interop.WindowInteropHelper(this).Handle!=IntPtr.Zero || hud.Registered)
          throw new Exception("Expected offscreen window");
      monitor.Stop();updates.Stop();
      string root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"h4q"+Guid.NewGuid().ToString("N").Substring(0,12));
      Directory.CreateDirectory(root);
      string game=System.IO.Path.Combine(root,"gameinfo.gi");
      string original="GameInfo {\n FileSystem {\n SearchPaths {\n Game csgo\n Game core\n }\n }\n}\n";
      File.WriteAllText(game,original);
      sys.permitMock=true;
      run.Start(root,"mock",0,BotPlan.Decode("0004202",false));
      install=BotInstall.Check(root);
      if(sys.launches!=1 || !run.Active || run.ShouldRestore() || !Stage.Present(root)) throw new Exception("setup failure");
      Console.WriteLine("Before close: requested launch and no CS2 process, plugin present="+Stage.Present(root)+" timeout expired="+run.ShouldRestore());
      Console.WriteLine("Raise Quit.Click");
      B("Quit").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
      Console.WriteLine("Restoring="+managing);
      var frame=new DispatcherFrame();
      var deadline=DateTime.UtcNow.AddSeconds(40);
      var timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(80) };
      timer.Tick+=delegate { if(!managing || DateTime.UtcNow>deadline)frame.Continue=false; };
      timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
      if(managing) throw new TimeoutException("closing never completed");
      sys.game=true;
      Console.WriteLine((run.Active && !run.ShouldRestore() && run.SeenGame && closeOnExit && watcher.IsEnabled && Stage.Present(root)?"PASS":"FAIL")+" pending launch after Quit: late CS2, active="+run.Active+" state="+BotSession.Inspect(root)+" plugin="+Stage.Present(root));
      sys.game=false;
      if(!run.ShouldRestore()) throw new Exception("game ended without restoration");
      frame=new DispatcherFrame();
      deadline=DateTime.UtcNow.AddSeconds(45);
      // Use a new timer to allow the live watcher to observe process termination.
      timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(80) };
      timer.Tick+=delegate { if((!run.Active && !managing) || DateTime.UtcNow>deadline)frame.Continue=false; };
      timer.Start(); Dispatcher.PushFrame(frame); timer.Stop();
      if(run.Active || managing || !closing)throw new Exception("watcher did not restore and close");
      Console.WriteLine("PASS watcher restored and closed after simulated game exit");
      if(File.ReadAllText(game)!=original || Bundle.Present(root) || Stage.Present(root)) throw new Exception("Cleanup incomplete");
      File.Delete(game);
      Directory.Delete(root);
      sys.permitMock=false;
    }
    internal void Probe(Fake sys){
      typeof(BotRun).GetProperty("Root").SetValue(run,AppDomain.CurrentDomain.BaseDirectory,null);
      typeof(BotRun).GetProperty("Key").SetValue(run,new string('b',64),null);
      gameRunning=true;plan=BotPlan.Decode("0004202",false);
      if(new System.Windows.Interop.WindowInteropHelper(this).Handle!=IntPtr.Zero)throw new Exception("owner HWND not expected");
      hud=new Hud(this,HudAdjust,HudAction);
      if(hud.Registered)throw new Exception("unexpected hotkey");
      var content=(Border)typeof(Hud).GetField("content",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(hud);
      Func<bool> canApply=()=>((Button)content.FindName("Apply")).IsEnabled; Action<string> hudClick=name=>{var key=(Button)content.FindName(name); Console.WriteLine("HUD button "+name+" Enabled="+key.IsEnabled+" text="+key.Content); if(key.IsEnabled)key.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));};
      Action<string> click=name=>{if(!B(name).IsEnabled)throw new Exception("disabled "+name);B(name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));};
      ReceiveFrame(RoomState.Parse("1|已开局|0|1|4|[A:1:12345678:992]|0004202|0|竞技 · 我方 CT · 0∶2 · 第 3 回合|0|4|0"));
      click("EnemyPlus");
      Console.WriteLine((outbound=="2|enemyadd|0004202|0"?"PASS":"FAIL")+" relative control "+outbound);
      ReceiveFrame(RoomState.Parse("2|人机目标 CT 0 / T 5|0|1|5|[A:1:12345678:992]|0004202|0|竞技 · 我方 CT · 0∶2 · 第 3 回合|0|5|0"));
      foreach(string route in new[]{"Message","Relay","F8"}){
        if(route=="F8")hudClick("Invite");else click(route);
        string actual=T("EnemyCount").Text;
        Console.WriteLine((actual=="5" && BotPlan.Parse(sys.copied).Count==5 && sys.copied.Contains("对战 "+actual+" 名 T")?"PASS":"FAIL")+" invite route="+route+" live opponent="+actual+" parsed="+BotPlan.Parse(sys.copied).Count+" text="+sys.copied.Split('\n')[1].Trim());
      }
      ReceiveFrame(RoomState.Parse("2|已开局|0|1|5|[A:1:12345678:992]|0004202|0|竞技 · 我方 T · 6∶6 · 第 13 回合|5|0|1"));
      hudClick("Invite");
      Console.WriteLine((BotPlan.Parse(sys.copied).Count==5 && BotPlan.Parse(sys.copied).Side==1 && sys.copied.Contains("对战 5 名 CT")?"PASS":"FAIL")+" invite halftime side="+BotPlan.Parse(sys.copied).Side+" live opponent="+T("EnemyCount").Text+" parsed="+BotPlan.Parse(sys.copied).Count+" text="+sys.copied.Split('\n')[1].Trim());
      plan=BotPlan.Decode("0004202",true);
      ReceiveFrame(RoomState.Parse("2|已开局|0|1|5|[A:1:12345678:992]|0004202|1|竞技 · 我方 T · 12∶3 · 第 16 回合|5|0|1"));
      click("NextMap");Console.WriteLine("Modal= "+T("ModalTitle").Text+" Body= "+T("Body").Text);
      ReceiveFrame(RoomState.Parse("2|正在自动开局|1|1|0|||1|准备中|0|0|0"));
      ReceiveFrame(RoomState.Parse("2|已应用开局|1|1|4|[A:1:12345678:992]|0104202|1|竞技 · 我方 CT · 1∶0 · 第 2 回合|0|4|0"));
      Console.WriteLine("Target= "+room.Plan.Code()+" current="+T("TeamHint").Text+" Modal="+ModalVisible);
      if(ModalVisible && B("Do").IsEnabled)click("Do");
      Console.WriteLine((outbound==null?"PASS":"FAIL")+" already auto-rotated to the selected map, old confirm sent="+outbound);
      outbound=null;
      ReceiveFrame(RoomState.Parse("3|切换地图中|1|1|4||0104202|1|准备中|0|4|0"));
      sys.copied="";
      hudClick("Apply");
      Console.WriteLine((!canApply() && sys.copied=="" && outbound==null?"PASS":"FAIL")+" HUD tuning despite map switch="+outbound);
      outbound=null;
      ReceiveFrame(RoomState.Parse("0|正在自动开局|1|1|0|||0|准备中|0|0|0"));
      sys.copied="";
      hudClick("Apply");
      Console.WriteLine((!canApply() && sys.copied=="" && outbound==null?"PASS":"FAIL")+" awaiting connection, actual copied length="+sys.copied.Length+" status="+T("Status").Text);
      hud.Dispose();hud=null;
      typeof(BotRun).GetProperty("Root").SetValue(run,null,null);
    }
  }
  sealed class Fake:Desktop {
     public string copied;
     public bool game, permitMock;
     public int launches;
     public override void Copy(string value){copied=value;}
     public override void Open(string value){throw new Exception("Open disabled");}
     public override void Run(string exe,string cmd){throw new Exception("Run disabled");}
     protected override void StartPrivate(System.Diagnostics.ProcessStartInfo info){
       if(!permitMock || info.FileName!="mock") throw new Exception("Steam disabled");
       launches++;
     }
     public override bool FocusGame(){return false;}
     public override bool GameOpen(){return game;}
     [STAThread]
     public static void Main(){
       var a=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
       System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
       var f=new Fake();var w=new AppWindow(f,false); w.Probe(f);w.Close();
       try{new AppWindow(f,true).PendingClose(f);a.Shutdown();}
       catch(Exception ex){Console.WriteLine("Runner error "+ex.GetType().Name+" "+ex.Message); Environment.ExitCode=1;}
     }
  }
}


