using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Hideout
{
    internal sealed partial class AppWindow
    {
        void CommandBook() { new CommandBrowser(this).Open(); }

        // Only fixed action IDs go to the room. Team lines never leave the copy path.
        sealed class CommandBrowser
        {
            const int Limit=480, Rows=6, Picked=6;
            const string TeamWarning="战队仅可复制。手动加队与自动组队冲突，请勿同时使用。";
            static readonly string[] Tabs={"全部","常用","武器","饰品与报告","战队","规则","已选"};
            static readonly string[] Weapons={
                "Dual Berettas","P250","Five-SeveN","Desert Eagle","CZ75-Auto","R8 Revolver",
                "PP-Bizon","P90","MP5-SD","MP9","MP7","MAC-10","UMP-45","MAG-7","Sawed-Off","Nova",
                "XM1014","FAMAS","Galil AR","M4A4","M4A1-S","AK-47","AUG","SG 553","SSG 08",
                "AWP","SCAR-20","G3SG1","Negev","M249"
            };
            static readonly string[] Aliases=("elite双枪 p250 fn57 deagle沙鹰 cz75a r8左轮 bison野牛 p90 mp5sd mp9 mp7 mac10 ump45 "+
                "mag7 sawedoff nova xm1014 famas galilar m4a1 m4a1s ak47 aug sg556 ssg08鸟狙 awp大狙 scar20 g3sg1 negev m249").Split(' ');
            static readonly Brush Cold=Paint("#8AC6FF"), Warm=Paint("#FFD18A"), Dark=Paint("#111923"),
                Edge=Paint("#354456"), Soft=Paint("#283545"), Selected=Paint("#344135");
            sealed class Item
            {
                public int Group;
                public string Id, Title, Info, Text, Search;
                public Brush Tint;
            }
            readonly AppWindow w;
            readonly List<Item> items=new List<Item>(), chosen=new List<Item>();
            readonly StackPanel rows=new StackPanel { Height=Rows*48 };
            readonly Button[] tabs=new Button[Tabs.Length];
            readonly TextBlock hint=Label("",13,Pale), tally=Label("",13,Pale);
            readonly TextBox query=new TextBox { Height=36, MaxLength=64, AcceptsReturn=false, TextWrapping=TextWrapping.NoWrap,
                VerticalContentAlignment=VerticalAlignment.Center, VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,
                Padding=new Thickness(0), BorderThickness=new Thickness(0), Background=Brushes.Transparent };
            readonly DispatcherTimer watch=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(650) };
            Button back, forward;
            bool live;
            int group=1, page, ct=-1, t=-1, mode=-1, side=-1;
            public CommandBrowser(AppWindow owner) { w=owner; }
            static TextBlock Label(string value,double size,Brush brush)
            {
                return new TextBlock { Text=value, Foreground=brush, FontSize=size, VerticalAlignment=VerticalAlignment.Center,
                    TextTrimming=TextTrimming.CharacterEllipsis };
            }
            Button Key(string label,double width,Action action)
            {
                var b=new Button { Content=label, Width=width, Height=32, FontSize=13, Padding=new Thickness(2,0,2,0) };
                b.Click+=delegate { if (b.IsEnabled) w.Guard(action); };
                return b;
            }
            static void DockTo(DockPanel panel,UIElement element,Dock dock)
            {
                DockPanel.SetDock(element,dock); panel.Children.Add(element);
            }
            public void Open()
            {
                Load();
                w.Dialog("对局指令库","", "",false,"完成",Finish,"清空已选",delegate { chosen.Clear(); Draw(); });
                var host=w.Find<StackPanel>("Slots");
                w.Show("Slots",true);
                var bar=new DockPanel { LastChildFill=true };
                var icon=Label("\uE721",15,Pale);
                icon.FontFamily=new FontFamily("Segoe MDL2 Assets");
                icon.Margin=new Thickness(13,0,10,0);
                DockTo(bar,icon,Dock.Left);
                var reset=Key("清除",54,delegate { query.Clear(); query.Focus(); });
                reset.Style=(Style)w.page.Resources["bare"];
                DockTo(bar,reset,Dock.Right);
                var search=new Grid();
                var watermark=Label("搜索武器、战队、选手或指令",14,Pale);
                watermark.IsHitTestVisible=false;
                search.Children.Add(watermark); search.Children.Add(query);
                AutomationProperties.SetName(query,"搜索全部指令");
                bar.Children.Add(search);
                host.Children.Add(new Border { Background=Dark, BorderBrush=Edge, CornerRadius=new CornerRadius(9),
                    BorderThickness=new Thickness(1), Child=bar });
                var filters=new StackPanel { Orientation=Orientation.Horizontal, Margin=new Thickness(0,11,0,8) };
                int[] widths={49,55,55,98,55,55,95};
                for(int i=0;i<Tabs.Length;i++)
                {
                    int number=i;
                    var tab=Key(Tabs[i],widths[i],delegate {
                        if(number==Picked) query.Clear();
                        group=number; page=0; Draw();
                    });
                    if(i>0)tab.Margin=new Thickness(8,0,0,0);
                    filters.Children.Add(tabs[i]=tab);
                }
                host.Children.Add(filters);
                hint.Height=25;
                host.Children.Add(hint);
                host.Children.Add(rows);
                var footer=new DockPanel { Margin=new Thickness(0,7,0,0) };
                back=Key("上一页",64,delegate { page--; Draw(); });
                forward=Key("下一页",64,delegate { page++; Draw(); });
                back.Margin=new Thickness(0,0,7,0);
                DockTo(footer,forward,Dock.Right); DockTo(footer,back,Dock.Right);
                footer.Children.Add(tally); host.Children.Add(footer);
                rows.PreviewMouseWheel+=(s,e)=>{
                    if(e.Delta<0 && forward.IsEnabled)page++;
                    else if(e.Delta>0 && back.IsEnabled)page--;
                    else return;
                    Draw(); e.Handled=true;
                };
                query.TextChanged+=delegate {
                    bool empty=String.IsNullOrWhiteSpace(query.Text);
                    watermark.Visibility=query.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
                    group=empty ? 1 : 0; page=0; Draw();
                };
                watch.Tick+=delegate { if(!rows.IsVisible)watch.Stop(); else Sync(false); };
                rows.IsVisibleChanged+=delegate { if(rows.IsVisible)watch.Start(); else watch.Stop(); };
                if(rows.IsVisible)watch.Start();
                Sync(true); query.Focus();
            }
            void Add(int category,string id,string name,string detail,Brush color,string terms)
            {
                string text=(id=="ctsub" || id=="tsub") ? "" : w.ConsoleText(id);
                items.Add(new Item { Group=category, Id=id, Title=name, Info=detail, Tint=color,
                    Text=Safe(text)?text:"", Search=Tabs[category]+" "+name+" "+detail+" "+terms+" "+id+" "+text });
            }
            void Load()
            {
                Add(1,"ctadd","CT 人机 +1","增加一名反恐精英",Cold,"警");
                Add(1,"ctsub","CT 人机 −1","仅私房可精确移除一名",Cold,"警 减少");
                Add(1,"tadd","T 人机 +1","增加一名恐怖分子",Warm,"匪");
                Add(1,"tsub","T 人机 −1","仅私房可精确移除一名",Warm,"匪 减少");
                Add(1,"restart","重新开局","竞技比赛会清空双方比分",Brushes.White,"重启 重开比赛 重开回合");
                Add(1,"clear","恢复方案","清除己方人机，恢复方案人数",Brushes.White,"清空 重置");
                Add(2,"gunauto","恢复自主购买","交还武器选择权",Lemon,"bot_buy 默认");
                for(int i=0;i<Weapons.Length;i++)
                {
                    string kind=i<6?"手枪":i<13?"冲锋枪":i<17?"霰弹枪":i<24?"步枪":i<28?"狙击枪":"机枪";
                    Add(2,"gun"+i.ToString("00",CultureInfo.InvariantCulture),Weapons[i],kind+"  ·  统一武器",Brushes.White,Aliases[i]);
                }
                Add(3,"reroll","重抽饰品","刷新人机饰品",Mint,"皮肤 换肤");
                Add(3,"style0","自动报告","回合伤害报告  ·  Auto",Brushes.White,"自动");
                Add(3,"style1","经典报告","回合伤害报告  ·  Classic",Brushes.White,"经典");
                Add(3,"style2","完美报告","回合伤害报告  ·  PW",Brushes.White,"完美");
                Add(5,"ffon","友军伤害 · 开","开启队友伤害",Warm,"友伤");
                Add(5,"ffoff","友军伤害 · 关","关闭队友伤害",Cold,"友伤");
                Add(5,"bhopon","自动连跳 · 开","按住跳跃连续起跳",Warm,"兔子跳");
                Add(5,"bhopoff","自动连跳 · 关","恢复普通跳跃",Cold,"兔子跳");
                Add(5,"knifeon","允许丢刀","可使用丢弃键扔刀",Warm,"刀具");
                Add(5,"knifeoff","禁止丢刀","关闭刀具丢弃",Cold,"刀具");
                Add(5,"showbots","显示人机标记","计分板显示 BOT",Brushes.White,"名字 名称");
                Add(5,"showplayers","选手名牌","使用拟真计分板样式",Brushes.White,"名字 名称");
                Add(5,"freeze0","取消冻结","下回合直接开打",Warm,"准备时间");
                Add(5,"freeze4","冻结 4 秒","自定义准备时间，竞技默认 15 秒",Cold,"购买时间");
                Add(5,"scoutson","跳狙飞人 · 开","低重力与 SSG 08，重开比赛",Warm,"scouts_on");
                Add(5,"scoutsoff","跳狙飞人 · 关","还原重力，重开比赛",Cold,"scouts_off");
                using(var stream=typeof(AppWindow).Assembly.GetManifestResourceStream("Commands.txt"))
                {
                    if(stream==null)return;
                    using(var reader=new StreamReader(stream))
                    {
                        string line;
                        while((line=reader.ReadLine())!=null)
                        {
                            if(!line.StartsWith("bot_add_",StringComparison.Ordinal) || !Safe(line))continue;
                            bool ctLine=line.StartsWith("bot_add_ct ",StringComparison.Ordinal);
                            string slot=ctLine?"1":"2", prefix=ctLine?"ct":"t";
                            var match=Regex.Match(line,"\\A(?:bot_add_"+prefix+" \"([a-zA-Z0-9_.-]{1,32})\";){5}"+
                                "mp_teamlogo_"+slot+" [a-zA-Z0-9]+;mp_teamname_"+slot+" ([a-zA-Z0-9. -]{1,48})\\z");
                            if(!match.Success)continue;
                            var roster=String.Join("  ·  ",match.Groups[1].Captures.Cast<Capture>().Select(p=>p.Value));
                            string title=(ctLine?"CT":"T")+"  /  "+match.Groups[2].Value;
                            items.Add(new Item { Group=4, Title=title, Info=roster, Text=line, Tint=ctLine?Cold:Warm,
                                Search="战队 "+title+" "+roster+" "+line });
                        }
                    }
                }
            }
            static bool Safe(string value)
            {
                return !String.IsNullOrWhiteSpace(value) && value.Length<=Limit && value.All(c=>c>=32 && c<=126);
            }
            bool Online { get { return w.Connected && w.room.Plan!=null; } }
            void Sync(bool force)
            {
                bool active=Online;
                int c=active?w.room.CTBots:-1, a=active?w.room.TBots:-1;
                int m=active?w.room.Plan.Mode:-1, s=active?w.room.Plan.Side:-1;
                if(!force && active==live && c==ct && a==t && m==mode && s==side)return;
                live=active;ct=c;t=a;mode=m;side=s;
                w.T("Body").Text=(live?"私人房间已连接":"离线复制，按 ~ 粘贴到控制台")+
                    "      CT 人机  "+(ct<0?"—":ct.ToString())+"      T 人机  "+(t<0?"—":t.ToString());
                Draw();
            }
            string Locked(Item item)
            {
                if(!live)return item.Text==""?"需连接私人房间":"";
                if(HideoutShared.RoomActions.Scouts(item.Id) && mode!=0)return "跳狙仅限经典人机";
                if(item.Group==2 && mode>1)return "当前玩法自动分配武器";
                bool c=item.Id=="ctadd" || item.Id=="ctsub", a=item.Id=="tadd" || item.Id=="tsub";
                if(mode!=0 && (c && side==0 || a && side==1))return "当前玩法只能调整敌方人机";
                if(item.Id=="ctsub" && ct==0 || item.Id=="tsub" && t==0)return "队内没有人机";
                return "";
            }
            void Run(Item item)
            {
                if(item.Group==4) { w.Copy(item.Text,"已复制战队指令。请先停用自动组队。");return; }
                if(live!=Online || (live && (mode!=w.room.Plan.Mode || side!=w.room.Plan.Side)))
                {
                    Sync(true); w.Note("房间状态已变化，请重新确认操作。");return;
                }
                Sync(false);
                if(Locked(item)=="")w.CommandAction(item.Id);
            }
            string Bundle() { return String.Join(";",chosen.Select(item=>item.Text)); }
            void Toggle(Item item)
            {
                if(!chosen.Remove(item))
                {
                    if(item.Text=="")return;
                    chosen.Add(item);
                    if(!Safe(Bundle())) { chosen.Remove(item); w.Note("组合超过 480 个字符，请分批复制。");return; }
                }
                Draw();
            }
            void Finish()
            {
                if(chosen.Count==0) { w.Dismiss();return; }
                string text=Bundle();
                if(!Safe(text)) { w.Note("组合过长，请分批复制。");return; }
                w.Copy(text,chosen.Any(i=>i.Group==4) ? "已复制组合。使用战队指令前请先停用自动组队。" :
                    "已按选择顺序复制 "+chosen.Count+" 条指令，在游戏中按 ~ 粘贴并回车。");
            }
            void Draw()
            {
                for(int i=0;i<tabs.Length;i++)
                {
                    var tab=tabs[i];
                    tab.Background=i==group?Selected:Soft;
                    tab.Foreground=i==group?Lemon:Pale;
                    tab.BorderBrush=i==group?Lemon:Edge;
                }
                tabs[Picked].Content="已选  "+chosen.Count;
                var terms=query.Text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                var results=group==Picked ? chosen :
                    items.Where(item=>(group==0 || item.Group==group) &&
                        terms.All(word=>item.Search.IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
                int pages=Math.Max(1,(results.Count+Rows-1)/Rows);
                page=Math.Max(0,Math.Min(pages-1,page));
                back.IsEnabled=page>0; forward.IsEnabled=page+1<pages;
                var visible=results.Skip(page*Rows).Take(Rows).ToList();
                bool teams=group==4 || visible.Any(i=>i.Group==4) || group==Picked && chosen.Any(i=>i.Group==4);
                hint.Text=teams?TeamWarning:group==2?"统一武器适用于经典人机和双人突围。":
                    group==3?"饰品与回合报告需要对应增强插件。":
                    group==5?"跳狙飞人仅经典私房可用。部分规则要到下一轮才生效。":
                    group==Picked?"按选中顺序合并。点击序号即可移除。":
                    "点击 ＋ 加入组合，按选择顺序合并复制。";
                hint.Foreground=teams?Warm:Pale;
                rows.Children.Clear();
                foreach(var item in visible) rows.Children.Add(Row(item));
                if(visible.Count==0)
                {
                    var message=Label(group==Picked?"还没选中指令，点击左侧的 ＋ 加入组合。":
                        group==4 && !items.Any(i=>i.Group==4)?"未找到内置战队指令表。":"没有匹配的指令，试试其他关键词。",15,Pale);
                    message.HorizontalAlignment=HorizontalAlignment.Center;message.Margin=new Thickness(0,112,0,0);
                    rows.Children.Add(message);
                }
                tally.Text="第 "+(page+1)+" / "+pages+" 页    ·    "+results.Count+" 项    ·    组合 "+Bundle().Length+" / "+Limit;
                w.B("Do").Content=chosen.Count==0?"完成":"合并复制  ·  "+chosen.Count+" 项";
                w.Show("Other",chosen.Count>0);
            }
            FrameworkElement Row(Item item)
            {
                int index=chosen.IndexOf(item);
                var line=new DockPanel { Height=48 };
                var pick=Key(index<0?"＋":(index+1).ToString(),33,delegate { Toggle(item); });
                pick.IsEnabled=item.Text!="";
                pick.Margin=new Thickness(0,0,11,0);
                pick.Foreground=index<0?Pale:Lemon;
                pick.Background=index<0?Soft:Selected;
                pick.ToolTip=!pick.IsEnabled?"仅支持私房直接操作":index<0?"加入组合":"移出组合";
                ToolTipService.SetShowOnDisabled(pick,true);
                AutomationProperties.SetName(pick,pick.ToolTip+" "+item.Title);
                DockTo(line,pick,Dock.Left);
                string reason=Locked(item);
                bool send=live && item.Group!=4;
                var go=Key(reason!=""?(live?"受限":"仅私房"):send?"发送":"复制",73,delegate { Run(item); });
                go.IsEnabled=reason=="";
                go.Foreground=send && go.IsEnabled?Mint:Pale;
                go.ToolTip=reason!=""?reason:send?"发送到当前私人房间":item.Text;
                ToolTipService.SetShowOnDisabled(go,true);
                AutomationProperties.SetName(go,go.Content+" "+item.Title);
                DockTo(line,go,Dock.Right);
                var title=Label(item.Title,15,item.Tint);
                title.FontWeight=FontWeights.DemiBold; title.Width=161;
                title.ToolTip=item.Title;
                DockTo(line,title,Dock.Left);
                var detail=Label(item.Info,12.5,Pale);
                detail.Margin=new Thickness(0,0,7,0);
                detail.ToolTip=item.Info+(item.Text!=""?"\n"+item.Text:"");
                line.Children.Add(detail);
                return new Border { BorderBrush=Edge, BorderThickness=new Thickness(0,0,0,1), Height=48, Child=line };
            }
        }
    }
}
