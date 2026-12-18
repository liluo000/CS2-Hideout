using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Hideout
{
    // Linked only into Verify. All clicks use the real dialog and the fake Desktop clipboard.
    internal sealed partial class AppWindow
    {
        sealed class BookUi
        {
            readonly UIElementCollection slots;
            public BookUi(AppWindow owner) { slots=owner.Find<StackPanel>("Slots").Children; }
            public static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
            public void Tab(int index) { Click((Button)((StackPanel)slots[1]).Children[index]); }
            public void Search(string text)
            {
                var bar=(DockPanel)((Border)slots[0]).Child;
                ((TextBox)((Grid)bar.Children[2]).Children[1]).Text=text;
            }
            public Button Row(int i,bool pick=false)
            {
                var row=(Border)((StackPanel)slots[3]).Children[i];
                return (Button)((DockPanel)row.Child).Children[pick?0:1];
            }
            DockPanel Footer { get { return (DockPanel)slots[4]; } }
            public void Next() { Click((Button)Footer.Children[0]); }
            public bool Count(int expected) { return ((TextBlock)Footer.Children[2]).Text.Contains(" "+expected+" 项"); }
        }

        internal void RunBookChecks(BotRun runner,Action<bool,string> test,Action<string> render,Func<string> copied)
        {
            var savedRun=run;var savedPlan=plan;bool savedGame=gameRunning;
            var ui=new BookUi(this);
            try
            {
                plan=BotPlan.Decode("0004202",false);
                CommandBook();
                test(!ui.Row(1).IsEnabled && !ui.Row(3).IsEnabled && !ui.Row(1,true).IsEnabled,
                    "Offline decrement cannot kick an entire team");
                BookUi.Click(ui.Row(2,true));BookUi.Click(ui.Row(0,true));BookUi.Click(B("Do"));
                test(copied()==ConsoleText("tadd")+";"+ConsoleText("ctadd"),"Batch preserves selection order");
                BookUi.Click(B("Other"));ui.Tab(4);
                test(ui.Count(80),"All 40 embedded rosters for both teams");
                for(int i=0;i<4;i++)BookUi.Click(ui.Row(i,true));
                BookUi.Click(B("Do"));
                test(copied().StartsWith("bot_add_ct ") && copied().Contains("mp_teamname_2 Falcons") &&
                    !copied().Contains("mp_teamname_2 Team Vitality") && copied().Length<=480,"Batch length cap");
                ui.Tab(6);test(ui.Count(3),"Selected list survives tabs");
                ui.Search("niko");test(ui.Count(2),"Global player search");
                ui.Search("not-a-roster;quit");test(ui.Count(0),"Search terms never become commands");
                Dismiss();

                run=runner;gameRunning=true;
                room=new RoomState { Plan=plan.Clone(), Arena=0, People=2, Bots=7, CTBots=3, TBots=4,
                    Reply="已应用开局", Description="经典人机", Relay="" };
                lastReceived=DateTime.UtcNow;
                CommandBook();render("commands");
                test(T("Body").Text.Contains("3") && T("Body").Text.Contains("4"),"Live team totals");
                ui.Tab(4);render("teams");
                var rosters=new HashSet<string>();
                for(int i=0;i<80;i++)
                {
                    if(i>0 && i%6==0)ui.Next();
                    BookUi.Click(ui.Row(i%6));
                    if(copied().StartsWith("bot_add_"))rosters.Add(copied());
                }
                test(rosters.Count==80 && outbound==null,"Every roster is unique and copy only");
                ui.Tab(0);test(ui.Count(133),"Complete command catalog");
                ui.Tab(2);test(ui.Count(31),"Thirty weapons and buy reset");
                ui.Search("大狙");test(ui.Count(1),"AWP alias");
                lastReceived=DateTime.UtcNow;room.Plan.Mode=3;BookUi.Click(ui.Row(0));
                test(outbound==null && !ui.Row(0).IsEnabled,"Changed mode blocks stale weapon action");
                ui.Search("");test(!ui.Row(0).IsEnabled && ui.Row(2).IsEnabled,"Nonclassic locks human team");
                room.Plan.Side=1;room.CTBots=0;CommandBook();
                test(ui.Row(0).IsEnabled && !ui.Row(1).IsEnabled && !ui.Row(2).IsEnabled,"Empty team and reversed side");
                room.Plan=plan.Clone();room.CTBots=3;
                var ids=new List<string>{"ctadd","ctsub","tadd","tsub","restart","clear","gunauto"};
                for(int i=0;i<30;i++)ids.Add("gun"+i.ToString("00"));
                ids.AddRange(new[]{"reroll","style0","style1","style2"});
                ids.AddRange(new[]{"ffon","ffoff","bhopon","bhopoff","knifeon","knifeoff","showbots","showplayers","freeze0","freeze4","scoutson","scoutsoff"});
                for(int i=0;i<ids.Count;i++)
                {
                    string id=ids[i];
                    lastReceived=DateTime.UtcNow;CommandBook();
                    if(i>=6)ui.Search(id);
                    BookUi.Click(ui.Row(i<6?i:0));
                    if(id=="restart" || id=="scoutson" || id=="scoutsoff")
                    {
                        test(outbound==null && ModalVisible && T("Body").Text.Contains("清空双方比分"),"Warn before "+id);
                        BookUi.Click(B("Do"));
                    }
                    test(outbound!=null && outbound.Split('|')[1]==id,"Command dispatch "+id);
                    outbound=null;
                }
            }
            finally
            {
                if(ModalVisible)Dismiss();
                ClearLive();run=savedRun;plan=savedPlan;gameRunning=savedGame;UpdateState();
            }
        }
    }
}
