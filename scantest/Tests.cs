using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using Hideout;

internal static class Tests
{
    static int checks;
    static void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException(label);
        Console.WriteLine("ok " + label);
        checks++;
    }
    static string Save(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(name));
        File.WriteAllText(name, text, Encoding.UTF8);
        return name;
    }
    static string Key(string key, string value)
    {
        return "\"" + key + "\"\t\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }
    static void Token(BinaryWriter b, string s)
    {
        b.Write(Encoding.UTF8.GetBytes(s));
        b.Write((byte)0);
    }
    static string MakeItem(string library, string id, string title, bool map, bool split)
    {
        string dir = Path.Combine(library, @"steamapps\workshop\content\730", id);
        Directory.CreateDirectory(dir);
        if (title != null) Save(Path.Combine(dir, "publish_data.txt"), "\"publish_data\"\r\n{\r\n"+Key("title",title)+"\r\n}");
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            Token(w, "vpk");
            Token(w, map ? "maps" : "maps/prefabs");
            Token(w, "hide_fallback");
            w.Write(0U); w.Write((ushort)1); w.Write(split ? (ushort)1 : (ushort)32767);
            w.Write(0U); w.Write(32U); w.Write((ushort)65535);
            w.Write((byte)4);
            Token(w, ""); Token(w, ""); Token(w, "");
            string stem = Path.Combine(dir, id);
            using (var data = new BinaryWriter(File.Create(stem + (split ? "_dir.vpk" : ".vpk"))))
            {
                data.Write(0x55aa1234U); data.Write(split ? 2U : 1U); data.Write((uint)ms.Length);
                if (split) data.Write(new byte[16]);
                data.Write(ms.ToArray());
                if (!split) data.Write(new byte[32]);
                else File.WriteAllBytes(stem + "_001.vpk", new byte[32]);
            }
            return stem;
        }
    }
    static void Fixtures(string root)
    {
        string steam = Path.Combine(root, "Steam");
        string game = Path.Combine(root, "Test Library 1");
        string alt = Path.Combine(root, "Shared 2");
        string exe = Save(Path.Combine(steam, "steam.exe"), "");
        string gameExe = Save(Path.Combine(game, @"steamapps\common\custom-folder\game\bin\win64\cs2.exe"), "");
        Save(Path.Combine(steam, @"steamapps\libraryfolders.vdf"), "\"libraryfolders\"\r\n{\r\n\"0\"\r\n{\r\n" +
            Key("path", steam) + "\r\n}\r\n\"1\"\r\n{\r\n" + Key("path", game) +
            "\r\n}\r\n" + Key("2", alt) + "\r\n" + Key("3", @"\\blocked\host") + "\r\n}");
        Save(Path.Combine(game, @"steamapps\appmanifest_730.acf"), "\"AppState\" { " + Key("installdir", "custom-folder") + " }");
        MakeItem(game, "3336264890", "Dust 2 Hide and Seek", true, true);
        MakeItem(game, "3543075867", "Assets", false, true);
        MakeItem(alt, "12345678901", null, true, false);
        MakeItem(alt, "a1", "bad folder", true, true);
        MakeItem(alt, "000045", "leading zeros", true, true);
        MakeItem(steam, "22", "\u623f\u95f4 \"A\"\u202e", true, false);
        string partial = MakeItem(game, "87", "partial", true, true);
        File.WriteAllBytes(partial + "_001.vpk", new byte[30]);
        Save(Path.Combine(game, @"steamapps\workshop\content\730\81\81_legacy.bin"), "legacy");
        Save(Path.Combine(game, @"steamapps\workshop\content\730\82\82_dir.vpk"), "invalid magic");
        string corrupt = MakeItem(game, "83", "corrupt", true, true);
        using (var b = new BinaryWriter(File.OpenWrite(corrupt + "_dir.vpk")))
        {
            b.Seek(8, SeekOrigin.Begin);
            b.Write(uint.MaxValue);
        }
        var scan = SteamScan.ReadFrom(null, "", "none", @"\\remote\share", exe, steam);
        Check(scan.SteamExe == exe, "exe paths and registry folder duplicates");
        Check(scan.Cs2Exe == gameExe, "secondary library and custom manifest");
        Check(scan.Maps.Count == 3, "skips legacy, assets, malformed, invalid ids and partial transfers");
        Check(scan.Maps["3336264890"] == "Dust 2 Hide and Seek", "published title");
        Check(scan.Maps["12345678901"] == "hide_fallback", "old VDF, inline VPK, internal title");
        Check(scan.Maps["22"] == "\u623f\u95f4 \"A\"", "UTF-8, escaped quotes, bidi controls removed");
        File.WriteAllBytes(partial + "_001.vpk", new byte[32]);
        Check(SteamScan.ReadFrom(steam).Maps["87"] == "partial", "newly completed chunk is detected");
        using (File.Open(partial + "_001.vpk", FileMode.Open, FileAccess.Read, FileShare.None))
            Check(SteamScan.ReadFrom(steam).Maps.Count == 4, "chunk content never opened");
        var empty = SteamScan.ReadFrom(Path.Combine(root, "missing"));
        Check(empty.SteamExe == "" && empty.Cs2Exe == "" && empty.Maps.Count == 0, "missing install");
        using (var p = Process.GetCurrentProcess())
            Check(SteamScan.Running(p.ProcessName), "running process");
        Check(!SteamScan.Running("") && !SteamScan.Running(null) &&
              !SteamScan.Running("NonexistentTestApplication_1357"), "unknown process");
    }
    static void Main(string[] args)
    {
        string working = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        string fixtures = Path.GetFullPath(Path.Combine(working, "fixture-" + Guid.NewGuid().ToString("N")));
        if (!fixtures.StartsWith(working + "fixture-", StringComparison.OrdinalIgnoreCase) || Directory.Exists(fixtures))
            throw new InvalidOperationException("unsafe test path");
        Directory.CreateDirectory(fixtures);
        try { Fixtures(fixtures); }
        finally { Directory.Delete(fixtures, true); }
        if (args.Length == 1 && args[0] == "local")
        {
            var clock = Stopwatch.StartNew();
            var scan = SteamScan.Read();
            Console.WriteLine("initial scan {0:F2}ms", clock.Elapsed.TotalMilliseconds);
            Check(File.Exists(scan.SteamExe) && File.Exists(scan.Cs2Exe), "local Steam and CS2");
            Check(scan.Maps["3336264890"] == "Dust 2 Hide and Seek" && !scan.Maps.ContainsKey("3543075867"),
                  "local workshop map present, asset pack excluded");
            clock.Restart();
            for (int i = 0; i < 80; ++i)
                if (SteamScan.Read().Maps.Count != scan.Maps.Count) throw new InvalidOperationException("map count changed");
            Console.WriteLine("local {0} maps, average {1:F2}ms over 80 scans", scan.Maps.Count, clock.Elapsed.TotalMilliseconds / 80);
        }
        Console.WriteLine("passed {0}", checks);
    }
}
