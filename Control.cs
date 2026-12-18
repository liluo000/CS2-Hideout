using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using HideoutShared;

namespace Hideout
{
    internal sealed partial class AppWindow
    {
        int profile=-1;
        bool managing;
        static readonly string[] ProfileNames={"简单","混合","极限"};
        string ProfileName { get { return profile<0 ? install.Profile : ProfileNames[profile]; } }

        string ConsoleText(string action)
        {
            // A quota adjustment is handled by the server. bot_kick ct/t would
            // remove the entire team, so there is no offline decrement shortcut.
            return RoomActions.ConsoleText(action);
        }
        void CommandAction(string action)
        {
            if(!host || !bots || managing || !RoomActions.Known(action)) return;
            if(Connected && room.Plan!=null)
            {
                if(outbound!=null) {Note("等上一条指令确认后再操作。");return;}
                if(!RoomActions.Allowed(action,room.Plan.Mode,room.Plan.Side))
                {Note("当前玩法不支持此操作。");return;}
                // The F8 overlay confirms in place. Command library actions need a separate warning.
                if(ModalVisible && room.Plan.Mode==0 && (action=="restart" || RoomActions.Scouts(action)))
                {
                    string key=run.Key, code=room.Plan.Code();
                    Dialog("确认重开比赛",action=="restart"?"重开会清空双方比分，恢复开局阵营。":
                        "切换跳狙规则会重开比赛，清空双方比分。","只调整人数、难度或瞄准偏好时，可直接应用并保留比分。",
                        false,"确认重开",()=>{
                            Dismiss();
                            if(key!=run.Key || !Connected || room.Plan==null || room.Plan.Code()!=code)
                            {Note("房间状态已变化，请重新确认操作。");return;}
                            CommandAction(action);
                        },"取消",Dismiss);
                    return;
                }
                if(ModalVisible)Dismiss();
                SendPlan(action,room.Plan.Clone());
                return;
            }
            if(run.Active){Flash("正在连接私房，请等房间确认开局。");return;}
            var line=ConsoleText(action);
            if(line==""){Flash("精确调整人数需先连接增强私房。");return;}
            os.Copy(line);
            Flash(action.StartsWith("gun",StringComparison.Ordinal)
                ? "已复制装备指令。基础练习可能限制此命令，增强私房可直接发枪。"
                : "已复制到剪贴板。在自己的练习图按 ~ 粘贴并回车。");
        }
        string RoomDiagnostics()
        {
            string report="藏猫行动 4.1.3 · 内置 1.4.10 · "+ProfileName+"档\n";
            var active=room!=null && room.Plan!=null ? room.Plan : (initial??plan);
            report+=BotPlan.Codes[active.Arena]+" · "+BotPlan.Modes[active.Mode]+" · "+BotPlan.Teams[room!=null && room.Plan!=null ? room.Side : active.Side]+
                " · 方案 "+active.Count+" 机 · "+BotPlan.Skills[active.Skill]+"\n";
            if(room==null) return report+"尚未收到插件状态。请确认已进图，在控制台检查 css_plugins list。";
            report+=(Connected ? "已连接" : "等待连接")+" · "+room.People+" 人 · "+room.Bots+" 机";
            if(room.CTBots>=0)report+="（CT "+room.CTBots+" / T "+room.TBots+"）";
            return report+"\n"+room.Reply+" · "+room.Description;
        }
        void Profiles()
        {
            bool editable=host && !run.Active && !managing;
            Dialog("人机档案", "档案决定人机的基础能力，启动增强私房时加载。进入对局后，仍可按 F8 调整难度、瞄准与投掷。",
                editable ? "本次打开期间有效。跟随本机时保留已有档案，未安装时默认使用混合档。退出游戏后恢复原文件。"
                         : "仅队长能在启动增强私房前选择档案。",false,"完成",Dismiss,"上游项目说明  ↗",()=>os.Open(BotInstall.Docs));
            var list=Find<StackPanel>("Slots"); Show("Slots",true);
            string[] labels={"跟随本机","简单","混合","极限"};
            string[] notes={"当前识别为"+install.Profile+"档","适合熟悉路线和练枪","不同水平的人机一起上场","适合高强度对抗"};
            for(int i=0;i<4;i++)
            {
                int value=i-1;
                bool isOn=value==profile;
                var row=new Grid {Width=460};
                row.Children.Add(new TextBlock {Text=labels[i], FontSize=16, Foreground=isOn?Lemon:Brushes.White});
                row.Children.Add(new TextBlock {Text=notes[i], FontSize=14, Foreground=Pale, Margin=new Thickness(106,1,0,0)});
                row.Children.Add(new TextBlock {Text=isOn?"已选择":"选择", HorizontalAlignment=HorizontalAlignment.Right,
                    Foreground=isOn?Lemon:Pale,FontSize=14});
                var button=new Button {Content=row,Height=51, Margin=new Thickness(0,5,0,3), IsEnabled=editable,
                    BorderBrush=isOn?Lemon:Paint("#3A4859"), Background=Paint(isOn?"#303C37":"#151F2B")};
                button.Click+=delegate { if(editable){profile=value; UpdateState();Profiles();} };
                list.Children.Add(button);
            }
        }
        void BusyDialog(string title,string message)
        {
            managing=true;
            Dialog(title,message,"请保持此窗口开启，完成后会自动继续。",false,"处理中…",null,"",null);
            var bar=new ProgressBar { IsIndeterminate=true, Height=5, Foreground=Mint, Background=Paint("#2E3947"),BorderThickness=new Thickness(0) };
            Find<StackPanel>("Slots").Children.Add(bar); Show("Slots",true);
            page.IsEnabled=false;
            UpdateHud();
        }
        void ReadyDialog()
        {
            page.IsEnabled=true; managing=false; Dismiss();
        }
        async void StartRoom(string root)
        {
            if(managing)return;
            string steam=scan.SteamExe;
            var choice=plan.Clone();
            int selectedProfile=profile;
            ClearLive();
            BusyDialog("正在准备私人对局","正在核对已有文件并加载内置人机。首次准备可能需要一分钟，请勿同时启动游戏或更改插件。");
            try
            {
                await Task.Run(()=>run.Start(root,steam,choice.Arena,choice,selectedProfile));
                initial=choice; watcher.Start(); ReadyDialog(); InspectMod();
                Note("已请求 Steam 开图。单人也会自动开局，按 F8 调整。");
            }
            catch(Exception ex)
            {
                ReadyDialog();
                if(run.Active && os.GameOpen())watcher.Start();
                InspectMod(); Problem("未能启动增强模式",ex);
            }
        }
        async void RestoreRoom(bool onExit)
        {
            if(managing)return;
            watcher.Stop();
            string root=install.Root;
            BusyDialog("正在恢复游戏配置","正在核对本次会话的文件，撤销临时组件并恢复启动前的配置。");
            try
            {
                await Task.Run(()=>run.Stop(root));
                ClearLive(); ReadyDialog(); InspectMod();
                Note("已恢复启动前的配置并清理临时组件。");
                if(onExit || closeOnExit) Close();
            }
            catch(Exception ex)
            {
                ReadyDialog(); closeOnExit=false;
                if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
                InspectMod();
                Dialog("恢复未完成",ex.Message,"请保留备份，退出 CS2 后再试。恢复前不要进入普通匹配。",false,
                    "检查配置",BotDetails,"保留现场并退出",()=>{run=new BotRun(os); Close();});
            }
        }
    }
}
