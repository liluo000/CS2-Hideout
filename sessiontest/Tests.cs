// Optional single argument: path to an existing gameinfo.gi. The file is read only.
// Enable/Restore receive only the explicitly created scratch directory.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Hideout;

internal static class SessionTests
{
    const string Fixture = "\"GameInfo\"\r\n{\r\n FileSystem {\r\n  SearchPaths\r\n  {\r\n" +
        "  // Game csgo/addons/metamod\r\n  // Game csgo\r\n  Game_LowViolence csgo_lv\r\n" +
        "   Game\tcsgo\r\n   Game core\r\n  }\r\n }\r\n" +
        " Engine2 { note \"中文测试 { } // αβ\" }\r\n}\r\n";
    static string root, current, backup;
    static int passed;
    static void Assert(bool ok, string label)
    {
        if (!ok) throw new Exception("TEST FAILED: " + label);
        Console.WriteLine("PASS " + label);
        ++passed;
    }
    static void Reject(Action action, string label)
    {
        try { action(); }
        catch (Exception e)
        {
            if (e is IOException || e is InvalidOperationException || e is UnauthorizedAccessException) { Assert(true, label); return; }
            throw;
        }
        throw new Exception("Expected rejection: " + label);
    }
    static void Enable() { BotSession.Enable(root); }
    static void Restore() { BotSession.Restore(root); }
    static BotState State() { return BotSession.Inspect(root); }
    static void Write(string contents) { File.WriteAllText(current, contents, new UTF8Encoding(false)); }
    static void RoundTrip(byte[] original, string label)
    {
        File.WriteAllBytes(current, original);
        Assert(State() == BotState.Normal, label + " ordinary");
        Restore();
        Assert(File.ReadAllBytes(current).SequenceEqual(original) && !File.Exists(backup), label + " no-op");
        Enable();
        Assert(State() == BotState.Managed, label + " managed");
        string patched = File.ReadAllText(current);
        Assert(patched.Contains("Game\tcsgo/overrides/botprofile.vpk // Hideout-CS2-Bots-v1 ") &&
               patched.Contains("Game\tcsgo/addons/metamod") &&
               patched.Split('\n').Length == Encoding.UTF8.GetString(original).Split('\n').Length + 2, label + " added only two lines");
        Assert(File.ReadAllBytes(backup).SequenceEqual(original), label + " byte-for-byte backup");
        Reject(Enable, label + " duplicate enable");
        Restore();
        Assert(State() == BotState.Normal && File.ReadAllBytes(current).SequenceEqual(original) &&
               !File.Exists(backup) && Directory.GetFiles(root, "*.tmp").Length == 0, label + " exact recovery");
    }

    [DllImport("kernel32.dll", EntryPoint="CreateSymbolicLinkW", CharSet=CharSet.Unicode, SetLastError=true)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool MakeLink(string linkPath, string target, int flags);
    static void LinkTests()
    {
        var linked = Path.Combine(root, "testfile");
        File.WriteAllText(linked, Fixture);
        if (!MakeLink(backup, linked, 2))
        {
            Console.WriteLine("Link fixture unavailable on this Windows installation");
            return;
        }
        try
        {
            Assert(State()==BotState.Conflict, "reparse point rejected at backup");
            Reject(Enable,"link overwrite blocked");
            Assert(File.ReadAllText(linked) == Fixture, "link target unchanged");
        }
        finally { File.Delete(backup); }
    }
    static void Test(string[] args)
    {
        Assert(State() == BotState.Missing && BotSession.Inspect("") == BotState.Missing, "missing files");
        Reject(Enable, "no gameinfo");
        byte[] original = Encoding.UTF8.GetBytes(Fixture);
        RoundTrip(original, "CRLF");
        RoundTrip(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(Fixture.Replace("\r\n","\n")
            .Replace("Game\tcsgo", "\"Game\" \"csgo\""))).ToArray(), "BOM and quoted keys");
        if (args.Length == 1) RoundTrip(File.ReadAllBytes(args[0]), "copy of provided gameinfo");

        string ext = Fixture.Replace("// Game csgo/addons/metamod", "Game csgo/addons/metamod");
        Write(ext);
        Assert(State()==BotState.External, "external mod detected");
        Reject(Enable, "external activation protected");
        Reject(Restore, "external configuration not replaced");
        Assert(File.ReadAllText(current)==ext && !File.Exists(backup), "no change to external configuration");

        foreach (string bad in new [] {
            "Game csgo\r\n", Fixture.Replace("SearchPaths","NOTSearchPaths"), Fixture.Replace("FileSystem","Wrong"),
            Fixture.Replace("Game core","Game csgo"), Fixture.TrimEnd().TrimEnd('}'),
            Fixture.Replace("Game\tcsgo","// Game csgo"), Fixture.Replace("Engine2","FileSystem"),
            Fixture.Replace("Game core", "Game \"unclosed"), Fixture.Replace("Game core","\"{x\" \"foo\0bar\"") })
        {
            Write(bad);
            Assert(State()==BotState.Conflict, "ambiguous or invalid document");
            Reject(Enable, "malformed document protected");
            Assert(File.ReadAllText(current)==bad && !File.Exists(backup), "malformed document unchanged");
        }
        Write(Fixture);
        Enable();
        byte[] patched = File.ReadAllBytes(current);
        File.AppendAllText(current,"\n// external update");
        byte[] changed = File.ReadAllBytes(current);
        Assert(State()==BotState.Conflict, "update during bot session detected");
        Reject(Restore,"update not overwritten");
        Reject(Enable,"cannot enable during conflict");
        Assert(File.ReadAllBytes(current).SequenceEqual(changed) && File.ReadAllBytes(backup).SequenceEqual(original),
               "update and backup retained");
        File.WriteAllBytes(current, patched);
        File.AppendAllText(backup, " ");
        Assert(State()==BotState.Conflict, "altered backup detected");
        Reject(Restore,"altered backup refused");
        File.Delete(backup);
        Assert(State()==BotState.Conflict, "missing backup detected");
        Reject(Restore,"missing backup refused");
        File.WriteAllBytes(backup, original);
        Restore();
        File.WriteAllBytes(backup, original);
        Assert(State()==BotState.Conflict, "pre-existing backup detected");
        Reject(Enable, "pre-existing backup protected");
        File.Delete(backup);
        using (var f = File.Open(current, FileMode.Open, FileAccess.Read, FileShare.Read))
            Reject(Enable, "externally locked file prevents replacement");
        Assert(!File.Exists(backup) && File.ReadAllBytes(current).SequenceEqual(original) &&
            Directory.GetFiles(root,"*.tmp").Length == 0, "failed activation leaves no artifacts");
        Enable();
        using (var f = File.Open(current, FileMode.Open, FileAccess.Read, FileShare.Read))
            Reject(Restore, "externally locked file prevents restoration");
        Assert(State()==BotState.Managed, "locked restoration retry possible");
        Restore();
        int won = 0;
        var tasks = Enumerable.Range(0,4).Select(n => new Thread(() => {
            try { Enable(); Interlocked.Increment(ref won); }
            catch (InvalidOperationException) {}
            catch (IOException) {}
        })).ToArray();
        foreach (var thread in tasks) thread.Start();
        foreach (var thread in tasks) thread.Join();
        Assert(won==1 && State()==BotState.Managed, "only one concurrent activation");
        Restore();
        Assert(File.ReadAllBytes(current).SequenceEqual(original), "concurrent activation reversible");
        LinkTests();
    }
    static int Main(string[] args)
    {
        string parent = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        root = Path.GetFullPath(Path.Combine(parent, "session-test-" + Guid.NewGuid().ToString("N")));
        if (!root.StartsWith(parent+"session-test-", StringComparison.OrdinalIgnoreCase) || Directory.Exists(root))
            throw new Exception("Unexpected scratch path");
        Directory.CreateDirectory(root);
        current = Path.Combine(root,"gameinfo.gi"); backup = Path.Combine(root, BotSession.BackupName);
        try { Test(args); Console.WriteLine("Passed {0} session checks",passed); return 0; }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
            {
                foreach (var file in Directory.GetFiles(root)) File.Delete(file);
                Directory.Delete(root);
            }
        }
    }
}
