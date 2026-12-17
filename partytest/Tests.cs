// Compile with the .NET Framework C# compiler and Party.cs only. No Steam or network calls.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Hideout;

internal static class PartyTests
{
    const string Mirage = "3615968422";
    const string Office = "3644811896";
    const string Web = "https://steamcommunity.com/sharedfiles/filedetails/?id=";
    const string Native = "steam://url/CommunityFilePage/";
    const string Lobby = "steam://joinlobby/730/109775241000000000/76561198012345678";
    const string Relay = "[A:1:123456789:54321]";
    static int count, failed;
    static void Check(bool ok, string message)
    {
        count++;
        if (ok) return;
        failed++;
        Console.WriteLine("FAIL " + message);
    }
    static void Parsed(string text, string map, string address, string name)
    {
        try
        {
            var party = Party.Parse(text);
            Check(party.MapId == map && party.Target == address,
                  name + " returned [" + party.MapId + "] [" + party.Target + "]");
        }
        catch (Exception e) { Check(false, name + " threw " + e.GetType().Name); }
    }
    static void Ambiguous(string text, string name)
    {
        try { Party.Parse(text); Check(false, name + " must not choose a target"); }
        catch (FormatException) { Check(true, name); }
    }
    static void Reject(string text)
    {
        Parsed(text, "", "", "reject " + (text == null ? "(null)" : text.Substring(0, Math.Min(120, text.Length))));
    }
    static void RoundTrip()
    {
        var names = new Dictionary<string, string>();
        Check(Map.Picks.Select(x => x.Id).Distinct().Count() == Map.Picks.Length, "unique workshop IDs");
        Check(Map.Lookup("3480527509", names).Title == "Hide and Seek | Trinity", "Trinity official title");
        Check(Map.Picks.Count(x => x.Title.StartsWith("Prophunt ") && x.Line2.Contains("F")) >= 3, "Prop keys");
        foreach (var id in new[] { Mirage, Office, "3608612434", "3480527509" })
            Check(Map.Picks.Any(x => x.Id == id), "expected map " + id);

        names[Mirage] = "Untrusted override";
        names["3480000000"] = "User map\r\n" + Lobby + "\nconnect " + Relay + ";quit";
        var custom = Map.Lookup("3480000000", names);
        Check(Map.Lookup(Mirage, names).Title == "Prophunt Mirage", "local title cannot override curated one");
        Check(!custom.Title.Any(Char.IsControl) && custom.Title.Length <= 70, "display name sanitized");
        Check(!custom.Invite("").Contains("User map") && !custom.Invite("").Contains("quit"), "no local metadata in invite");
        foreach (Map map in Map.Picks.Concat(new[] { custom, Map.Lookup("3880000000", names) }))
        {
            Check(map.Web == Web + map.Id && map.Steam == Native + map.Id, "canonical links " + map.Id);
            Check(map.Cmd == "map_workshop " + map.Id && Regex.IsMatch(map.Cmd, @"\Amap_workshop [0-9]+\z"),
                  "map command only " + map.Id);
            foreach (string address in new[] { "", Relay, Lobby })
            {
                string message = map.Invite(address);
                Parsed(message, map.Id, address, "round trip " + map.Title + " " + address);
                Check(message.Contains(map.Web), "share URL");
                if (address == Lobby) Check(message.EndsWith("\r\n" + Lobby), "explicit lobby link");
                if (address == Relay) Check(message.EndsWith("\r\nconnect " + Relay), "one-line connect");
            }
            foreach (var bad in new[] { null, " ", "https://example.invalid", "connect " + Relay,
                Relay + ";quit", Relay + "\nquit", Lobby + "\r\nquit", Lobby + " -exec test", Lobby + "?x=1" })
                Check(map.Invite(bad) == map.Invite(""), "bad destination removed from invite: " + bad);
        }
    }
    static void Accept()
    {
        foreach (var text in new[] { Mirage, " \n\t" + Mirage + " ", Web + Mirage, Native + Mirage,
            Web + Mirage + "&l=schinese", Web + Mirage + "#comments",
            "https://steamcommunity.com/workshop/filedetails/?id=" + Mirage,
            "http://steamcommunity.com/sharedfiles/filedetails?l=english&id=" + Mirage,
            "HTTPS://STEAMCOMMUNITY.COM/SHAREDFILES/FILEDETAILS/?ID=" + Mirage,
            Web + Mirage + "\n" + Native + Mirage })
            Parsed(text, Mirage, "", "single map: " + text);

        foreach (var text in new[] { Lobby, "\t" + Lobby + "\r\n", "Joining\n" + Lobby, Lobby + " " + Lobby })
            Parsed(text, "", Lobby, "lobby: " + text);
        foreach (var text in new[] { Relay, Relay + ":0", "connect " + Relay, "connect " + Relay + ":0",
            "Connected to " + Relay + ":0\r\nOther status text", Relay + "  " + Relay })
            Parsed(text, "", Relay, "relay: " + text);
        Parsed("[A:1:4294967295:1048575]", "", "[A:1:4294967295:1048575]", "uint and 20-bit max values");
        Parsed("地图\n" + Web + Office + "\r\n" + Lobby, Office, Lobby, "multiline lobby + map");
        Parsed("地图：" + Web + Office + "。好友：" + Lobby + "。", Office, Lobby, "Chinese punctuation around links");
        Parsed("房间：" + Relay, "", Relay, "Chinese labels");
        Parsed("一起玩\n" + Web + Mirage + "\nconnect " + Relay + ":0", Mirage, Relay, "multiline relay + map");
    }
    static void Invalid()
    {
        foreach (string id in new[] { "0", "", "00000000", "1234567", "1234567890123", "-12345678",
            "+3615968422", "３６１５９６８４２２", Mirage + ".0", Mirage + ";quit", Mirage + "/other" })
        {
            Reject(id);
            Reject(Web + id);
            Check(!Party.IsId(id), "map ID validation: " + id);
            try { Map.Lookup(id, new Dictionary<string,string>()); Check(false, "lookup accepted invalid id"); }
            catch (ArgumentException) { Check(true, "lookup rejected invalid id"); }
        }
        foreach (string input in new[] { null, " \n ", "cs2", "not an invitation", "connect localhost:27015",
            new string('x', 32768) + " " + Lobby, "steam://run/730", "steam://connect/127.0.0.1:27015",
            "https://steamcommunity.com.example.invalid/sharedfiles/filedetails/?id=" + Mirage,
            "https://steamcommunity.com@example.invalid/sharedfiles/filedetails/?id=" + Mirage,
            "https://example.invalid/link?" + Web + Mirage, "https://example.invalid/" + Native + Mirage,
            "ftp://steamcommunity.com/sharedfiles/filedetails/?id=" + Mirage,
            "https://steamcommunity.com/other/filedetails/?id=" + Mirage, "prefix" + Web + Mirage,
            "prefix" + Lobby, "prefix" + Relay, "connect " + Relay + ":27015", Relay + ":0;quit",
            "[A:1:4294967296:1]", "[A:1:234:1048576]", "[A:1:0:1]", "[A:1:-1:1]", "[A:1:12:]",
            "[A:2:123:4]", "[U:1:123:4]", "[A:1:123:4", "[A:1:1:2:3]", "[A:1:１２:３４]",
            Lobby.Replace("/730/", "/440/"), Lobby.Substring(0, Lobby.Length - 1), Lobby + "0",
            Lobby.Replace("7656119", "0000000") }) Reject(input);
        foreach (string suffix in new[] { ";quit", "/+exec", "&echo", "%0Aquit", "\0quit", "?x=quit", ".exe", "\"quit\"" })
        {
            Reject(Lobby + suffix);
            Reject(Relay + suffix);
        }
        Ambiguous(Web + Office + "\n" + Web + Mirage, "multiple map URLs");
        Ambiguous(Web + Office + "&id=" + Mirage, "ambiguous map parameters");
        Ambiguous(Web + Office + "&l=schinese&ID=" + Mirage, "ambiguous map parameters with language");
        Ambiguous(Lobby + "\t" + Relay, "mixed lobby / relay");
        Ambiguous(Lobby + "\n" + Lobby.Replace("678", "679"), "two lobbies");
        Ambiguous(Relay + "\n[A:1:123:1]", "two relays");
    }
    static void KeepOnlySafeFields()
    {
        var sources = new[] { Web + Mirage + "&x=ignore;quit\n" + Relay + " ;quit",
            Web + Mirage + "#foo\nconnect " + Relay + ":0\r\nquit",
            Native + Mirage + "\r\n" + Lobby + "\r\nquit", Web + Mirage + " \n" + Lobby + " --foo" };
        foreach (string input in sources)
        {
            string expected = input.Contains(Relay) ? Relay : Lobby;
            var p = Party.Parse(input);
            Check(p.MapId == Mirage && p.Target == expected, "retain only valid data");
            var map = Map.Lookup(p.MapId, new Dictionary<string, string>());
            string invite = map.Invite(p.Target);
            Check(!invite.Contains("quit") && !invite.Contains("foo") && !invite.Contains(";"), "no extra text in invite");
            Check(map.Cmd == "map_workshop " + Mirage, "no extra map commands");
            Check(invite.EndsWith(expected == Relay ? "\r\nconnect " + Relay : "\r\n" + Lobby), "clean destination");
        }
    }
    public static int Main()
    {
        RoundTrip();
        Accept();
        Invalid();
        KeepOnlySafeFields();
        Console.WriteLine("{0}/{1} checks passed", count - failed, count);
        return failed == 0 ? 0 : 1;
    }
}
