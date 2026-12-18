// Compile with Party.cs and BotPlan.cs using .NET Framework C# 5. No I/O outside this process.
using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Hideout;

internal static class BotPlanTests
{
    const string Relay = "[A:1:123456789:54321]";
    const string Lobby = "steam://joinlobby/730/109775241000000000/76561198012345678";
    const string Marker = "[CS2BOT:1:0:0:0:5:2:0:2]";
    static int checks, combinations, maxLength;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("Failed: " + label);
        checks++;
    }
    static void Throws(Action action, string label)
    {
        try { action(); }
        catch (FormatException) { checks++; return; }
        throw new Exception("Expected FormatException: " + label);
    }
    static bool Same(BotPlan x, BotPlan y)
    {
        return x != null && y != null && x.Enhanced == y.Enhanced && x.Arena == y.Arena &&
            x.Side == y.Side && x.Count == y.Count && x.Skill == y.Skill &&
            x.Aim == y.Aim && x.Nades == y.Nades;
    }
    static void Basics()
    {
        var plan = new BotPlan();
        Check(Same(plan, BotPlan.Parse(Marker)), "defaults");
        Check(plan.Invite("").Contains("\r\n" + Marker + "\r\n"), "v1 marker");
        Check(String.Join(",", BotPlan.Codes) == "de_dust2,de_mirage,de_inferno,de_nuke,de_ancient", "map ids");
        Check(String.Join(",", BotPlan.Maps) == "炙热沙城 II,荒漠迷城,炼狱小镇,核子危机,远古遗迹", "map labels");
        Check(String.Join(",", BotPlan.Teams) == "CT,T", "human sides");
        Check(String.Join(",", BotPlan.Skills) == "简单,普通,困难,专家", "skills");
        Check(String.Join(",", BotPlan.Aims) == "混合,躯干,头部", "aims");
        Check(String.Join(",", BotPlan.Grenades) == "关闭,较少,正常,较多,最多", "grenades");
        foreach (string input in new [] { null, "", "\n", "ordinary text", Lobby, Relay, Map.Picks[0].Invite(Relay) })
            Check(BotPlan.Parse(input) == null, "unrelated text ignored");
        Check(Same(plan, BotPlan.Parse(" \r\n" + Marker + "\t ")), "whitespace");
        Check(Same(plan, BotPlan.Parse("message " + Marker + " text")), "flattened invitation");
        Check(BotPlan.Parse("run arbitrary commands\n" + Marker + "\nexec random.cfg").Command() == plan.Command(),
              "commands ignored, never echoed");
        foreach (string bad in new [] { null, "invalid", "steam://run/730", Relay + ";quit", Lobby + "&foo",
            "connect " + Relay, Relay + "\r\n" + Lobby, "https://example.invalid", Marker, Map.Picks[0].Web })
            Check(plan.Invite(bad) == plan.Invite(""), "untrusted addresses stripped");
        foreach (string bad in new [] {
            Marker + "\n" + Marker, Marker + "\n[CS2BOT", "[cs2bot " + Marker,
            Marker + "\r\n[CS2BOT:1:1:0:0:5:2:0:2]", "[CS2BOT]", Marker.TrimEnd(']'),
            Marker.Replace("BOT:1", "BOT:2"), Marker.Replace("BOT:1", "BOT:01"),
            Marker.Replace("BOT", "bot"), Marker.Replace(":5:", ":0:"), Marker.Replace(":5:", ":6:"),
            Marker.Replace(":5:", ":05:"), Marker.Replace(":5:", ":５:"), Marker.Replace(":5:", ":5;quit:"),
            Marker.Replace(":5:", ":5:1:"), Marker.Replace(":5:", ":5\n:"), "x" + Marker, Marker + "x",
            Marker + ";\u0000", Marker + " " + new string('a', 32768), new string('b', 32768) + " " + Marker })
            Throws(() => BotPlan.Parse(bad), "invalid or ambiguous marker");
        int[] upper = { 1, 4, 1, 5, 3, 2, 4 };
        for (int i = 0; i < upper.Length; ++i)
        {
            string[] parts = Marker.TrimEnd(']').Split(':');
            parts[i + 2] = (upper[i] + 1).ToString(CultureInfo.InvariantCulture);
            Throws(() => BotPlan.Parse(String.Join(":", parts) + "]"), "index above maximum");
            parts[i + 2] = "-1";
            Throws(() => BotPlan.Parse(String.Join(":", parts) + "]"), "index negative");
        }
        foreach (var broken in new [] {
            new BotPlan { Arena = -1 }, new BotPlan { Arena = 5 }, new BotPlan { Side = -1 },
            new BotPlan { Side = 2 }, new BotPlan { Count = 0 }, new BotPlan { Count = 6 },
            new BotPlan { Skill = -1 }, new BotPlan { Skill = 4 }, new BotPlan { Aim = -1 },
            new BotPlan { Aim = 3 }, new BotPlan { Nades = -1 }, new BotPlan { Nades = 5 } })
        {
            Throws(() => broken.Command(), "invalid command field");
            Throws(() => broken.Invite(""), "invalid invite field");
        }
    }
    static void Exercise(BotPlan plan)
    {
        combinations++;
        string[] aim = { "mixed", "body", "head" };
        string[] nades = { "off", "less", "normal", "more", "max" };
        var team = plan.Side == 0 ? "CT" : "T";
        var enemy = plan.Side == 0 ? "T" : "CT";
        var command = plan.Command();
        maxLength = Math.Max(command.Length, maxLength);
        Check(Regex.IsMatch(command, @"\A[a-zA-Z0-9_; ]{1,255}\z"), "single bounded ASCII command");
        string[] fragments = command.Split(';');
        Check(!command.Contains("mp_humanteam") && fragments.Contains("mp_free_armor 0") &&
            fragments.Contains("mp_maxrounds 24") && fragments.Contains("mp_overtime_enable 0"),
            "competitive setup allows halftime, no free armor, 24 rounds and no OT");
        string[] expected = { "mp_autoteambalance 0", "mp_limitteams 0", "mp_free_armor 0",
            "mp_maxrounds 24", "mp_overtime_enable 0", "bot_quota_mode normal", "bot_kick", "bot_join_team " + enemy,
            plan.Enhanced ? "bot_aim " + aim[plan.Aim] : "sv_auto_adjust_bot_difficulty 0",
            plan.Enhanced ? "bot_nades " + nades[plan.Nades] : "bot_difficulty " + plan.Skill,
            plan.Enhanced ? null : "custom_bot_difficulty " + (plan.Skill + 2),
            "bot_quota " + plan.Count, "mp_warmup_end", "mp_restartgame 1" };
        Check(fragments.SequenceEqual(expected.Where(s => s != null)), "expected command order and mode");
        foreach (var address in new [] { "", Relay, Lobby })
        {
            string message = plan.Invite(address);
            var parsed = BotPlan.Parse(message);
            var transport = Party.Parse(message);
            Check(Same(plan, parsed), "round-trip all fields");
            Check(transport.Target == address && transport.MapId == "", "no workshop map confusion");
            Check(!message.Contains("http") && !message.Contains(";") && !message.Contains("bot_") &&
                  !message.Contains("mp_") && !message.Contains("exec "), "no console setup in invitation");
            Check(message.Contains(BotPlan.Maps[plan.Arena]) && message.Contains("选 " + team) &&
                  message.Contains(plan.Count + " 名 " + enemy), "human-readable settings");
            Check(plan.Enhanced ? message.Contains(BotPlan.Aims[plan.Aim]) && message.Contains(BotPlan.Grenades[plan.Nades])
                               : message.Contains(BotPlan.Skills[plan.Skill]), "human-readable mode");
            if (address != "") Check(message.EndsWith(address == Relay ? "connect " + Relay : Lobby), "safe destination");
        }
    }
    public static int Main()
    {
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
        Basics();
        foreach (bool enhanced in new [] { false, true })
        for (int arena = 0; arena <= 4; arena++)
        for (int side = 0; side <= 1; side++)
        for (int count = 1; count <= 5; count++)
        for (int skill = 0; skill <= 3; skill++)
        for (int aim = 0; aim <= 2; aim++)
        for (int nades = 0; nades <= 4; nades++)
            Exercise(new BotPlan { Enhanced = enhanced, Arena = arena, Side = side, Count = count,
                                   Skill = skill, Aim = aim, Nades = nades });
        Console.WriteLine("BotPlan PASS: {0} settings combinations, {1} checks, max command {2} chars.",
                          combinations, checks, maxLength);
        return 0;
    }
}
