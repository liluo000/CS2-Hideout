using HideoutRoom;

// Exercises the actual pure rules without launching CS2 or invoking native calls.
internal static class GameplayTests
{
    static int checks;
    static void Test(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        checks++;
    }
    static void Main()
    {
        var rng = new Random(91023);
        var a = new Challenge();
        var plan = new Plan(0,0,0,5,2,0,2);
        // MR12: every possible decisive result in both directions, plus
        // a regulation draw. No ten-round rotation or early 12-0 victory.
        foreach (bool win in new[]{true,false})
        for (int other=0;other<=11;other++)
        {
            a = new Challenge();
            for (int i=1;i<=13+other;i++)
            {
                Test(a.EnemyCount(plan,20,5)==5,"classic stable");
                Test(a.Finish(Challenge.Normal,i>other ? win : !win)==(i==13+other),
                     $"MR12 rotation with {other} opposing wins at round {i}");
            }
            Test(a.Wins==(win?13:other) && a.Rounds==13+other && a.Stage==1,"MR12 final score");
        }
        a = new Challenge();
        for (int i=1;i<=24;i++)
            Test(a.Finish(Challenge.Normal,i%2==0)==(i==24),"MR12 draw");
        Test(a.Wins==12 && a.Rounds==24 && a.Stage==1,"MR12 12-12");
        a = new Challenge();
        for (int i=1; i<=10; ++i)
        {
            a.Begin(Challenge.Duo,rng);
            Test(a.Stage==i, "duo stages");
            Test(a.EnemyCount(plan with { Mode=Challenge.Duo },20,2)==5+(i-1)/2,"duo quota");
            Test(!a.Finish(Challenge.Duo,false) && a.Stage==i,"duo retry");
            Test(a.Finish(Challenge.Duo,true)==(i==10),"duo rotation");
        }
        Test(a.Stage==1 && a.Wins==10 && a.Rounds==20,"duo clear");
        a = new Challenge();
        var drawn = new HashSet<int>();
        for (int i=1;i<=500;i++)
        {
            int last = a.WeaponIndex;
            a.Begin(Challenge.RandomArms, rng);
            Test(a.WeaponIndex != last && a.WeaponIndex >=0 && a.WeaponIndex<Challenge.Weapons.Length,"no duplicate draw");
            Test(Challenge.Weapons[a.WeaponIndex].All(c => char.IsAsciiLetterOrDigit(c)) && a.WeaponName.Length>0,"valid equipment");
            drawn.Add(a.WeaponIndex);
            Test(a.Finish(Challenge.RandomArms, false)==(i%10==0),"random rotation");
        }
        Test(drawn.Count==Challenge.Weapons.Length,"all weapon types reachable");
        a = new Challenge();
        var survival = plan with {Mode=Challenge.Waves,Count=3};
        for (int i=1;i<=200;i++)
        {
            a.Begin(Challenge.Waves,rng);
            int n = a.EnemyCount(survival,20,4);
            Test(n==Math.Min(10,2+i),"wave quota and cap");
            Test(a.EnemyCount(survival,10,5)==Math.Min(n,5),"competitive slot limit");
            Test(a.IsBoss(Challenge.Waves)==(i%5==0),"boss schedule");
            Test(a.EnemyHp(Challenge.Waves,false)==Math.Min(250,100+4*(i-1)),"hp cap");
            Test((a.EnemyHp(Challenge.Waves,true)>a.EnemyHp(Challenge.Waves,false)) == (i%5==0), "elite HP");
            Test(a.WaveWeapon==(i==1?"glock":i==2?"mp9":i<5?"galilar":"ak47"),"wave weapons");
            Test(a.Finish(Challenge.Waves,true)==(i%10==0),"rotation after 10 successful waves");
        }
        Test(!a.Finish(Challenge.Waves,false) && a.Stage==1,"wave loss");
        a.RescueUsed = true;
        a.Begin(Challenge.Waves,rng);
        Test(!a.RescueUsed,"rescue credit");
        Test(Challenge.Price(0)==1000 && Challenge.Price(1)==1500 && Challenge.Price(2)==2000,"shop prices");
        Test(Challenge.Heal(25)==65 && Challenge.Heal(93)==100 && Challenge.Heal(0)==0 && Challenge.Heal(150)==150,"health");
        a = new Challenge();
        a.Begin(Challenge.Infection,rng);
        Test(a.Kill(28,true,0)==false && a.Turned.Count==0 && !a.CanReturn(28,3.9f) && a.CanReturn(28,4),"infected bot four seconds");
        Test(a.Kill(42,false,10) && a.Turned.Contains(42),"survivor converted");
        Test(!a.CanReturn(42,11.9f) && a.CanReturn(42,12) && !a.CanReturn(42,12.5f),"return and cooldown");
        Test(!a.Kill(42,false,13) && a.Turned.Count==1,"already converted");
        Test(!a.CanReturn(3,10) && a.CanReturn(3,12),"late join");
        Test(Challenge.Outcome(false,0,-1)==0,"wait for humans");
        Test(Challenge.Outcome(true,1,0)==1 && Challenge.Outcome(true,1,1)==0,"survive timer");
        Test(Challenge.Outcome(true,0,23)==-1 && Challenge.Outcome(true,0,0)==-1,"outbreak");
        Test(Challenge.RestoreWinRule(Challenge.Infection,false,true), "restore default wins on map change");
        Test(!Challenge.RestoreWinRule(Challenge.Infection,true,true), "preserve original custom map rule");
        Test(!Challenge.RestoreWinRule(Challenge.Infection,true,false), "preserve later external change");
        Test(Challenge.RestoreWinRule(Challenge.Normal,true,false), "restore previous rule after changing mode");
        for(int i=0;i<9;i++) a.Kill(50+i,false,20);
        Test(a.EnemyCount(plan with{Mode=4},20,9)==1,"converted team cap");
        a.Begin(Challenge.Infection,rng);
        Test(a.Turned.Count==0 && a.DeadUntil.Count==0 && a.Boss==-1,"cure on next round");
        for (int side=0;side<2;side++)
        {
            var infectedPlan=plan with {Mode=Challenge.Infection,Side=side};
            var game=new Challenge();
            game.Begin(Challenge.Infection,rng);
            Test(game.TargetSide(infectedPlan,1,false)==side && game.TargetSide(infectedPlan,2,false)==side,
                 "party begins together");
            Test(game.TargetSide(infectedPlan,3,true)==1-side, "bots join the opposite side");
            game.Kill(2,false,1);
            Test(game.TargetSide(infectedPlan,2,false)==1-side && game.TargetSide(infectedPlan,1,false)==side,
                 "only the eliminated friend changes team");
            Test(game.TargetSide(infectedPlan,2,false,beforeSpawn:true)==side &&
                 game.TargetSide(infectedPlan,3,true,beforeSpawn:true)==1-side, "restore sides before spawn");
            Test(game.TargetSide(infectedPlan,4,false)==side,"late teammate remains a survivor");
            game.Forget(2);
            Test(game.TargetSide(infectedPlan,2,false)==side && !game.DeadUntil.ContainsKey(2),
                 "new connection does not inherit old conversion");
            game.Kill(2,false,5);
            for (int mode=Challenge.Normal;mode<=Challenge.Waves;mode++)
            {
                var changed=infectedPlan with {Mode=mode};
                Test(game.TargetSide(changed,2,false)==side && game.TargetSide(changed,3,true)==1-side,
                    "new mode never inherits an infection");
            }
            game.Begin(Challenge.Infection,rng);
            Test(game.TargetSide(infectedPlan,2,false)==side, "friend starts next round as survivor");
        }
        foreach (int m in new[]{Challenge.Duo,Challenge.Waves})
        {
            var game=new Challenge();
            game.Begin(m,rng);
            game.Finish(m,true);
            game.Advance(m,alreadyResolved:true);
            Test(game.Stage==2,"manual next after win does not skip two stages");
            game.Finish(m,false);
            game.Advance(m,alreadyResolved:true);
            Test(game.Stage==(m==Challenge.Waves?1:2),"manual next preserves retry after loss");
        }
        a.ExpectBots([1,2,3,4], 5, 120);
        Test(!a.NewBot(1, 121) && !a.NewBot(4, 121), "existing bot stays dead");
        Test(a.NewBot(7, 121) && !a.NewBot(7, 121.5f) && !a.NewBot(8,122), "add fifth bot just once");
        a.ExpectBots([1,2,3], 5, 140);
        a.MarkFallen(10);
        Test(!a.NewBot(10,141) && a.NewBot(11,141), "no resurrection after instant kill");
        Test(!a.NewBot(12,149), "additional spawn timeout");
        a.ExpectBots([1],3,150);
        a.Begin(Challenge.Normal,rng);
        Test(!a.NewBot(11,151), "reset on next round");
        for (int m=0; m<5; m++)
        for (int bots=1;bots<=5;bots++)
        for (int humans=1;humans<=5;humans++)
        {
            var b = new Challenge();
            var settings=plan with { Mode=m, Count=bots };
            b.Begin(m,rng);
            Test(b.EnemyCount(settings,20,humans)==bots,"initial quota");
            b.Advance(m);
            Test(b.EnemyCount(settings with {Count=3},20,humans)==(m==3 ? 4 : 3),"live configuration");
            Test(Challenge.Shop(m)==(m==1||m==3),"shop eligible");
        }
        for (int side=0;side<2;side++)
        for (int humans=1;humans<=5;humans++)
        {
            var b = new Challenge();
            var settings = plan with { Side=side,Count=1 };
            var own = side == 0 ? "ct" : "t";
            var enemy = side == 0 ? "t" : "ct";
            Test(b.Change(enemy+"sub",settings,20,humans)!=null, "minimum one enemy");
            Test(b.Change(own+"sub",settings,20,humans)!=null, "minimum zero allies");
            for(int i=2;i<=10;i++)
                Test(b.Change(enemy+"add",settings,20,humans)==null &&
                    b.EnemyCount(settings,20,humans)==i,"raise one side to ten");
            Test(b.Change(enemy+"add",settings,20,humans)!=null, "enemy limit");
            for(int i=1;i<=10-humans;i++)
                Test(b.Change(own+"add",settings,20,humans)==null && b.AllyCount(settings,20,humans)==i,
                    "allies share player slots");
            Test(b.Change(own+"add",settings,20,humans)!=null,"ten total per side");
            Test(b.AllyCount(settings,20,humans+1)==9-humans,"late human takes a bot slot");
            Test(b.AllyCount(settings,10,humans)==0 && b.EnemyCount(settings,10,humans)==10-humans,
                "ten-slot server cap");
            Test(b.Change("not-a-command",settings,20,humans)!=null && b.ManualBase==10,"invalid action no-op");
            b.ResetRoster();
            Test(b.Friends==0 && b.ManualBase==null,"restore saved count");
            var wave=settings with{Mode=Challenge.Waves};
            for(int i=0;i<9;i++) b.Advance(Challenge.Waves);
            Test(b.Change(enemy+"add",wave,20,humans)!=null && b.ManualBase==null,
                "wave at cap rejects addition");
            Test(b.Change(enemy+"sub",wave,20,humans)!=null && b.ManualBase==null,
                "automatic wave enemies protected");
        }
        var loadouts = new Challenge();
        var gunNames = new HashSet<string>();
        for (int g=0;g<30;g++)
        {
            string name = HideoutShared.RoomActions.Weapon("gun"+g.ToString("00"));
            Test(name.Length>0 && gunNames.Add(name) && name.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_'),
                 "valid distinct gun name");
            loadouts.Loadout=name;
            loadouts.RecordSpawn(15);
            loadouts.Loadout="";
            Test(loadouts.TakeGun(15)==name && loadouts.TakeGun(15)=="", "one gun per bot spawn");
            loadouts.Loadout=name;
            loadouts.RecordSpawn(17);
            loadouts.Forget(17);
            Test(loadouts.TakeGun(17)=="", "disconnect cannot leak gun");
        }
        Test(HideoutShared.RoomActions.Weapon("gun30")=="" && HideoutShared.RoomActions.Weapon("gunauto")=="",
             "reject out of range indices");
        Console.WriteLine($"Gameplay PASS: {checks} checks.");
    }
}
