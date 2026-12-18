using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace Hideout
{
    internal sealed partial class AppWindow
    {
        static readonly string[] HelpLines = {
            "竞技 · 12 回合换边，先赢 13 回合，12∶12 平局。",
            "合作闯 10 关，每两关增援。失败重试当前关。",
            "每回合统一随机武器，连续两轮不会重复。",
            "每波增加敌人，每 5 波有首领。团灭从头来。",
            "坚持 90 秒！被淘汰后转入感染方，持刀追击。"
        };
        readonly DispatcherTimer updates = new DispatcherTimer();
        Hud hud;
        RoomState room;
        int sequence, waitingId;
        DateTime lastReceived, deadline, flashUntil;
        string outbound, hudHint;
        BotPlan initial, lastPlan;
        bool reading;
        Action matchConfirm;
        bool Connected { get { return run.Active && room!=null && room.Arena>=0 && room.People>0 &&
            (DateTime.UtcNow-lastReceived).TotalSeconds < 4; } }
        bool WrongPracticeMode { get { return Connected && (room.Reply=="请在练习中选择竞技并重新开局" ||
            room.Reply=="请在练习中选择休闲并重新开局"); } }
        bool RoomReady { get { return Connected && room.Plan!=null && room.Plan.Arena==room.Arena &&
            !WrongPracticeMode && room.Reply!="切换地图中" && room.Reply!="正在自动开局"; } }
        bool SameGame { get { return RoomReady && plan.Enhanced &&
            plan.Mode==room.Plan.Mode && plan.Arena==room.Arena && plan.Side==room.Plan.Side; } }
        // Older frames may only say which side we started on. After halftime
        // that is insufficient for an action labelled "our team".
        bool LiveTeams { get { return bots && host && plan.Enhanced && RoomReady && room.Plan.Mode==0 &&
            room.HasLiveSide && room.CTBots>=0 && room.TBots>=0; } }
        bool Leftovers { get { return install.State==BotState.Normal && (Stage.Present(install.Root) || Bundle.Present(install.Root)); } }
        void InitLive(bool live)
        {
            Choice("ModeChoices",BotPlan.Modes,i=>{ plan.Mode=i; if(i!=0)plan.Enhanced=true; });
            for (int i=0;i<HelpLines.Length;i++) choices["ModeChoices"][i].ToolTip=HelpLines[i];
            Bind("Overlay",()=>{ if(hud!=null) { UpdateHud(); hud.Toggle(); } });
            Bind("Presets", PresetDialog);
            Bind("AllyPlus",()=>AdjustTeam(true,true));
            Bind("AllyMinus",()=>AdjustTeam(true,false));
            Bind("EnemyPlus",()=>AdjustTeam(false,true));
            Bind("EnemyMinus",()=>AdjustTeam(false,false));
            Bind("Rotation",()=>{
                if (!plan.Enhanced || !host) {Note("自动换图仅供增强私房队长使用。");return;}
                plan.Rotate=!plan.Rotate; UpdateState();
                if(SameGame) {var p=room.Plan.Clone();p.Rotate=plan.Rotate;SendPlan("tune",p);}
                else Note(plan.Rotate?"已为下一次开局开启自动换图。":"已为下一次开局关闭自动换图。");
            });
            Bind("NextMap",()=>{
                if(!host)return;
                if(!Connected) { plan.Arena=(plan.Arena+1)%5;UpdateState();return;}
                var next=(room.Plan??plan).Clone();next.Enhanced=true; next.Arena=(room.Arena+1)%5;
                ConfirmStart(next,"map");
            });
            if(!live)return;
            hud=new Hud(this,HudAdjust,HudAction);
            hud.Changed+=UpdateShortcut;
            ContentRendered+=delegate{
                UpdateShortcut();
                if(!hud.Registered)Note("快捷键已被占用，仍可点击「打开浮窗」。");
                else if(hud.Shortcut!="F8")Note("F8 已被占用，本次请按 "+hud.Shortcut+" 打开浮窗。");
            };
            updates.Interval=TimeSpan.FromMilliseconds(650);
            updates.Tick+=delegate { PollRoom(); };
            updates.Start();
            Closed+=delegate {updates.Stop();hud.Dispose();};
        }
        void UpdateShortcut()
        {
            if(hud==null || closing)return;
            B("Overlay").Content=hud.Visible ? "收起浮窗" : hud.Registered ? hud.Shortcut+"  浮窗" : "打开浮窗";
            B("Overlay").ToolTip=hud.Registered ? "快捷键 "+hud.Shortcut+"，按 Esc 收起" : "其他程序占用了快捷键，可手动打开";
        }
        void ClearLive()
        {
            CancelMatchRequests();
            initial=lastPlan=null;room=null;outbound=null;sequence=waitingId=0;
            flashUntil=DateTime.MinValue;
        }
        bool StillPlaying(RoomState origin)
        {
            return RoomReady && origin!=null && origin.Plan!=null &&
                origin.Arena==room.Arena && origin.Plan.Mode==room.Plan.Mode &&
                origin.Plan.Side==room.Plan.Side && room.Ack>=origin.Ack;
        }
        void CancelMatchRequests()
        {
            // Neither a pending edit nor an old map confirmation belongs to
            // the replacement match. Leave unrelated dialogs alone.
            outbound=null;
            if(matchConfirm!=null && okay==matchConfirm && ModalVisible && !managing)
            {
                Dismiss();
                Note("对局已变化，已取消原来的开局或换图请求。");
            }
            matchConfirm=null;
        }
        void Flash(string message)
        {
            hudHint=message;flashUntil=DateTime.UtcNow.AddSeconds(4);Note(message);UpdateHud();
        }
        void SendPlan(string action,BotPlan p)
        {
            if(!Connected){Flash("未连接私房，请检查 CS2 并重新进图。");return;}
            if(!RoomReady && !(action=="start" && room.Plan==null && room.Reply=="等待队长"))
            {Flash("正在等待私房开局，请稍后再试。");return;}
            if(outbound!=null){Flash("上一项修改还在等待确认。");return;}
            waitingId=sequence=Math.Max(sequence,room.Ack)+1;
            outbound=waitingId+"|"+action+"|"+p.Code()+"|"+(p.Rotate?"1":"0");
            deadline=DateTime.UtcNow.AddSeconds(9);
            flashUntil=DateTime.MinValue;
            UpdateState();
        }
        async void PollRoom()
        {
            if(reading || closing || managing)return;
            string key=run.Key;
            if(key==null)
            {
                if(room!=null || outbound!=null || initial!=null) {ClearLive();UpdateState();}
                if(flashUntil!=DateTime.MinValue && DateTime.UtcNow>=flashUntil) {flashUntil=DateTime.MinValue;UpdateHud();}
                return;
            }
            reading=true;
            try
            {
                if(room!=null && (DateTime.UtcNow-lastReceived).TotalSeconds>=4)
                {
                    room=null;CancelMatchRequests();UpdateState();
                }
                if(outbound!=null && DateTime.UtcNow>deadline)
                {
                    outbound=null;Flash("私房未确认修改，请检查对局后重试。");
                }
                string command=outbound??"poll";
                var frame=await Task.Run(()=>RoomState.Fetch(key,command));
                if(closing || managing || key!=run.Key)return;
                if(frame!=null) ReceiveFrame(frame);
                else if(room!=null && (DateTime.UtcNow-lastReceived).TotalSeconds>=4)
                {
                    room=null;CancelMatchRequests();UpdateState();
                }
            }
            catch(Exception){ if(!closing) {room=null;CancelMatchRequests();UpdateState();Note("私房状态读取失败，正在重连。");} }
            finally{reading=false;}
        }
        void ReceiveFrame(RoomState frame)
        {
            var previous=room;
            bool wasConnected=Connected;
            room=frame;lastReceived=DateTime.UtcNow;
            if(outbound!=null && room.Ack>=waitingId)
            {
                outbound=null;
                Flash(room.Reply=="已应用调整" ? "已应用调整，难度影响后续生成的人机。" : room.Reply);
            }
            if(previous!=null && (!wasConnected || !Connected || previous.Arena!=room.Arena ||
                (previous.Plan!=null && !StillPlaying(previous)))) CancelMatchRequests();
            if(Connected)
            {
                if(room.Plan!=null)
                {
                    if(lastPlan!=null && lastPlan.Arena!=room.Arena && plan.Arena==lastPlan.Arena)
                        plan.Arena=room.Arena;
                    lastPlan=room.Plan.Clone(); initial=null;
                }
                // Only an explicit idle room needs a desktop start. A mode change may reload the map.
                else if(outbound==null && initial!=null && room.Reply=="等待队长")
                {
                    var start=initial; initial=null; SendPlan("start",start);
                }
                else if(outbound==null && lastPlan!=null && room.Ack==0 && room.Reply=="等待队长")
                {
                    var restored=lastPlan.Clone(); restored.Arena=room.Arena;
                    lastPlan=null;SendPlan("start",restored);
                }
            }
            UpdateState();
        }
        void ConfirmStart(BotPlan next,string action)
        {
            if(!RoomReady || outbound!=null){Note("请等待私房开局后再切换。");return;}
            string key=run.Key;
            var origin=room;
            Dialog(action=="map"?"切换地图":"重新开局",
                "将进入"+BotPlan.Maps[next.Arena]+" · "+BotPlan.Modes[next.Mode]+"，我方选择 "+BotPlan.Teams[next.Side]+"。当前比分和挑战进度会被重置。",
                "只调整人机参数时，按 F8 可直接应用并保留当前回合。",false,"确认切换",()=>{
                    Dismiss();
                    if(key==null || key!=run.Key || !StillPlaying(origin) || outbound!=null)
                    {Note("房间状态已变化，请稍后重试。");return;}
                    plan=next;SendPlan(action,next);
                },"取消",Dismiss);
            matchConfirm=okay;
        }
        void AdjustTeam(bool ally,bool add)
        {
            if(!LiveTeams || managing || outbound!=null || ModalVisible)return;
            if(!B((ally?"Ally":"Enemy")+(add?"Plus":"Minus")).IsEnabled)return;
            // Resolve "our team" when the server consumes the request, so an
            // intervening halftime cannot turn a teammate into an opponent.
            SendPlan((ally?"ally":"enemy")+(add?"add":"sub"),room.Plan.Clone());
        }
        void ShowTeam(bool ally,int side)
        {
            string key=ally?"Ally":"Enemy";
            int count=side==0 ? room.CTBots : room.TBots;
            string label=(ally?"我方人机  ":"敌方人机  ")+BotPlan.Teams[side];
            T(key+"Title").Text=label;
            T(key+"Title").Foreground=Paint(side==0?"#95C9FF":"#F3C578");
            Find<Border>(key+"Panel").Background=Paint(side==0?"#20324A":"#352F25");
            T(key+"Count").Text=count.ToString();
            bool ready=outbound==null && !managing;
            B(key+"Minus").IsEnabled=ready && count>(ally?0:1);
            B(key+"Plus").IsEnabled=ready && count<10;
            System.Windows.Automation.AutomationProperties.SetName(B(key+"Minus"),label+" 减少一名");
            System.Windows.Automation.AutomationProperties.SetName(B(key+"Plus"),label+" 增加一名");
        }
        void ShowLive()
        {
            ShowChoice("ModeChoices",plan.Mode);
            bool teams=LiveTeams;
            Show("LiveRoster",teams);
            Show("Matchup",!teams);
            T("EnemyCaption").Text=teams?"敌方预设":"敌方人数";
            T("PlayBadge").Text=BotPlan.Modes[plan.Mode];
            B("Rotation").Content="自动换图 · "+(plan.Rotate?"开":"关");
            B("Rotation").ToolTip=plan.Mode==0?"完整比赛结束后再换图":"根据挑战进度换图";
            B("Rotation").Foreground=plan.Rotate?Lemon:Pale;
            B("Rotation").IsEnabled=host && plan.Enhanced && outbound==null;
            B("NextMap").IsEnabled=host && outbound==null;
            B("Presets").IsEnabled=host;
            B("Setup").IsEnabled=!host || outbound==null;
            B("Standard").IsEnabled=!run.Active;
            B("Guest").IsEnabled=!run.Active;
            B("Relay").Content=host?"生成直连邀请  →":"使用直连地址  →";
            if (!host || !plan.Enhanced)return;
            T("PlayTitle").Text="邀请好友一起玩";
            T("PlayHint").Text="进图后尝试自动读取房间地址。复制邀请发给\n好友，大家按 M 选 "+BotPlan.Teams[plan.Side]+"。若无地址，按 ~ 输入\nstatus，再点下方按钮生成直连邀请。";
            T("TeamTitle").Text="开启私人房间";
            T("TeamHint").Text=plan.Mode==0?"单人可开局。每半场 $800 起，无免费头盔和护甲。":"支持单人开局。进入地图后自动分队并添加人机。";
            T("ApplyNote").Text=HelpLines[plan.Mode].Replace("F8",hud==null?"F8":hud.Registered?hud.Shortcut:"浮窗");
            if (plan.Mode!=0 || plan.Rotate) {
                B("Setup").Content="查看玩法";B("Setup").ToolTip=HelpLines[plan.Mode];
            }
            if(!run.Active)
            {
                if(plan.Mode==0)T("PlayHint").Text="进图后点左下「我方人机」的 ＋ 添加队友。\n复制直连邀请发给好友，大家按 M 选 "+BotPlan.Teams[plan.Side]+"。\n若没有地址，按 ~ 输入 status 后生成邀请。";
                if(install.Verified && !gameRunning && install.State==BotState.Normal&&!Leftovers)
                    T("LaunchText").Text="启动增强人机";
                return;
            }
            B("Setup").Content="查看玩法";
            B("Setup").ToolTip="进入私人房间后，开局设置会自动应用";
            T("LaunchText").Text=gameRunning?"切回 CS2":"等待游戏启动…";
            if(!Connected)
            {
                T("Ready").Text="等待私房连接";
                T("MapState").Text=room!=null && room.Arena<0?"请进入支持的练习地图":"尚未收到游戏回执";
                T("ApplyNote").Text="进图后自动开局。若卡在选边界面，按 M 选择我方。";
                return;
            }
            T("Ready").Text="私人房已连接";
            T("MapState").Text=BotPlan.Maps[room.Arena]+" · "+room.People+" 真人 / "+room.Bots+" 人机";
            T("MapState").Foreground=Mint;
            if(!RoomReady)
            {
                bool switching=room.Reply=="切换地图中";
                T("TeamTitle").Text=WrongPracticeMode?"请重新选图":switching?"正在切换地图":"正在准备开局";
                T("TeamHint").Text=WrongPracticeMode?room.Reply+"。":"正在载入房间规则，请等待自动开局。";
                T("ApplyNote").Text=T("TeamHint").Text;
                B("Setup").IsEnabled=B("NextMap").IsEnabled=B("Rotation").IsEnabled=false;
                B("Setup").Content=WrongPracticeMode?"等待重新进图":switching?"正在切换…":"等待开局…";
                B("Setup").ToolTip=T("TeamHint").Text;
                return;
            }
            T("TeamTitle").Text=room.Plan==null?"准备开局":BotPlan.Modes[room.Plan.Mode]+"进行中";
            T("TeamHint").Text=outbound!=null?"正在等待私房确认…":String.IsNullOrEmpty(room.Description)?room.Reply:room.Description;
            B("ModStatus").Content="内置人机   /   已连接";B("ModStatus").Foreground=Mint;
            B("Setup").Content=outbound!=null?"等待确认…":SameGame?"应用调整":"应用并开局";
            B("Setup").ToolTip=SameGame?"保留比分，更新人数、难度、瞄准、投掷和换图规则":"确认后重新开局，比分和挑战进度清零";
            T("ApplyNote").Text=SameGame?"调整保留当前回合。难度影响后续生成的人机。":"变更玩法、地图或阵营需要重新开局。";
            if(teams)
            {
                ShowTeam(true,room.Side);ShowTeam(false,1-room.Side);
                T("ApplyNote").Text=outbound!=null ? "正在等待房间确认，人数以游戏实际入队为准。" :
                    !SameGame ? "加减只改当前对局。应用新方案会重新开局。" :
                    plan.Count!=room.Plan.Count ? "加减直接发送。应用调整后，敌方目标为 "+plan.Count+" 名。" :
                    "加减直接发送，保留比分。上方设置需点「应用调整」。";
            }
            if(room.Relay!="")B("Relay").Content="复制直连邀请  →";
            T("PlayHint").Text=(room.Relay!=""?"已读取房间地址，点击下方按钮复制邀请。":"未读取到地址，按 ~ 输入 status 手动生成。")+
                "\n进房后按 M 选 "+BotPlan.Teams[room.Plan==null?plan.Side:room.Side]+"。"+(hud!=null&&hud.Registered?hud.Shortcut:"顶部按钮")+" 可打开对局浮窗。\n退出 CS2 后会自动恢复启动前的配置。";
        }
        void LiveInvitation()
        {
            if(!host) {Flash("请让队长复制私房邀请。");return;}
            if(bots && run.Active && !RoomReady){Flash("请等待私房开局后再复制邀请。");return;}
            if(bots && Connected && room.Relay!="")
            {
                os.Copy(CurrentInvite(room.Relay));Flash("已复制本局直连邀请，可发给好友。");return;
            }
            os.Copy(CurrentInvite(""));
            Flash("已复制组队说明，未含地址。直连请回主面板生成。");
        }
        void HudAdjust(int n,int delta)
        {
            if(!bots || !host || ModalVisible)return;
            if(n==0)plan.Count=Math.Max(1,Math.Min(5,plan.Count+delta));
            if(n==1)plan.Skill=Math.Max(0,Math.Min(3,plan.Skill+delta));
            if(n==2 && plan.Enhanced)plan.Aim=Math.Max(0,Math.Min(2,plan.Aim+delta));
            if(n==3 && plan.Enhanced)plan.Nades=Math.Max(0,Math.Min(4,plan.Nades+delta));
            flashUntil=DateTime.MinValue;UpdateState();
        }
        void HudAction(string action)
        {
            if(action=="main") { if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal; Show();Activate();return; }
            if(action=="invite") { LiveInvitation();return; }
            if(!bots || !host || ModalVisible) {Flash("请先返回主面板确认当前操作。");return;}
            if(managing || outbound!=null || (run.Active && !RoomReady))
            {Flash("房间暂未就绪，请稍后再试。");return;}
            if(HideoutShared.RoomActions.Known(action)) { CommandAction(action);return; }
            if(RoomReady)
            {
                var p=room.Plan.Clone();
                if(action=="next" && p.Mode==0){Flash("竞技比赛会自动进入下一回合。");return;}
                if(action=="tune") {p.Count=plan.Count;p.Skill=plan.Skill;p.Aim=plan.Aim;p.Nades=plan.Nades;}
                SendPlan(action,p);return;
            }
            if(action=="tune" && !run.Active)
            {
                os.Copy(plan.Tune());Flash("已复制调整指令，在练习图按 ~ 粘贴回车。");return;
            }
            Flash("正在等待私房开局，请先返回主面板。");
        }
        void UpdateHud()
        {
            if(hud==null)return;
            bool switching=Connected && room.Reply=="切换地图中";
            bool active=bots && host && RoomReady;
            string title=!bots?"工坊 · "+selected.Title:BotPlan.Modes[active?room.Plan.Mode:plan.Mode]+"  /  "+BotPlan.Maps[active?room.Arena:plan.Arena];
            string status=!host?"好友由队长统一调整房间设置。":!bots?"请在主面板选择工坊地图和联机方式。":
                WrongPracticeMode || switching ? room.Reply+"。" :
                active?(outbound!=null?"等待房间确认…":room.Description+"\n"+(room.Plan.Mode==1||room.Plan.Mode==3?"人数为初始值，后续敌人随进度增加。":"难度用于后续生成的人机。")):
                run.Active?"正在等待私房连接。":plan.Enhanced?"未连接增强私房，可复制调整指令。":"基础模式仅调整人数和难度，需粘贴到控制台。";
            if(!WrongPracticeMode && DateTime.UtcNow<flashUntil)status=hudHint;
            hud.Update(title,status,active,plan.Count,plan.Skill,plan.Aim,plan.Nades,bots && host,
                active ? room.Plan.Mode==0 : plan.Mode==0);
            hud.SetEnhanced(plan.Enhanced);
            hud.QuickState(active ? room.CTBots : -1,active ? room.TBots : -1,true,
                !managing && outbound==null && !ModalVisible && (active || !run.Active));
            hud.QuickRules(active && room.Plan.Mode!=0 ? room.Plan.Side : -1,
                active && room.HasLiveSide ? room.Side : -1);
        }
        void PresetDialog()
        {
            Dialog("我的人机预设","保存当前地图、阵营、玩法、人机参数和自动换图设置。载入后可继续修改。","只保存在本机。载入预设不会自动改动正在进行的对局。",false,"完成",Dismiss,"",null);
            var list=Find<StackPanel>("Slots");Show("Slots",true);
            var store=new SavedPlans(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HideoutCS2","Profiles"));
            for(int i=0;i<5;i++)
            {
                int id=i; BotPlan item=null; bool invalid=false;
                try {if(interactive)item=store.Read(id);} catch(Exception){invalid=true;}
                var row=new Grid {Height=50};
                string label=item==null?(invalid?"无法读取":"空预设"):BotPlan.Modes[item.Mode]+"  ·  "+BotPlan.Maps[item.Arena]+"  ·  "+item.Count+" 人机";
                row.Children.Add(new TextBlock{Text="0"+(i+1)+"    "+label,VerticalAlignment=VerticalAlignment.Center,FontSize=14,Foreground=item==null?Pale:Brushes.White});
                var use=new Button{Content="载入",IsEnabled=item!=null && (!run.Active || item.Enhanced),Width=72,Height=35,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,90,0),FontSize=14};
                var save=new Button{Content=item==null&&!invalid?"保存":"覆盖",Width=74,Height=35,HorizontalAlignment=HorizontalAlignment.Right,FontSize=14};
                use.Click+=delegate { if(item==null)return;plan=item.Clone();Dismiss();SwitchTab(true);Note("已载入预设 0"+(id+1)+"。"); };
                save.Click+=delegate {
                    Action write=()=>{
                        if(!interactive)return;
                        try {store.Write(id,plan);PresetDialog();Note("已保存预设 0"+(id+1)+"。");}
                        catch(Exception){Note("无法写入本机预设，请检查目录权限。");}
                    };
                    if(item!=null||invalid)Dialog("覆盖预设 0"+(id+1),"原有参数将替换为当前面板设置。","",false,"确认覆盖",write,"返回",PresetDialog);
                    else write();
                };
                row.Children.Add(use);row.Children.Add(save);list.Children.Add(row);
            }
        }
    }
}
