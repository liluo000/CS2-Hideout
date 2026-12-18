using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Hideout
{
    internal enum BotState { Normal, Managed, External, Conflict, Missing }

    // Changes are confined to the exact current version of gameinfo.gi.
    // Installed mod templates are never used as originals or as replacements.
    internal static class BotSession
    {
        internal const string BackupName = "gameinfo.gi.hideout-v1.bak";
        const string Marker = "// Hideout-CS2-Bots-v1 ";
        const string Target = "gameinfo.gi";
        const string Warning = "配置已变化或备份不匹配。请保留 gameinfo.gi 和 " + BackupName + "，先检查更新或其他面板的改动。";

        sealed class Snapshot
        {
            internal BotState State;
            internal byte[] Original, Modified;
        }

        public static BotState Inspect(string csgo)
        {
            if (String.IsNullOrWhiteSpace(csgo)) return BotState.Missing;
            try { return Read(Root(csgo)).State; }
            catch (DirectoryNotFoundException) { return BotState.Missing; }
            catch (Exception) { return BotState.Conflict; }
        }

        public static void Enable(string csgo) { Apply(csgo, true); }
        public static void Restore(string csgo) { Apply(csgo, false); }

        static string Root(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.Length < 3 || path[1] != ':' ||
                    (path[2] != '\\' && path[2] != '/'))
                throw new IOException("未找到本地 CS2 目录。");
            string root = Path.GetFullPath(path).TrimEnd('\\');
            if (root.Length < 4 || new DriveInfo(root.Substring(0, 3)).DriveType == DriveType.Network)
                throw new IOException("游戏目录必须位于本地磁盘。");
            for (var dir = new DirectoryInfo(GamePath.ForIO(root)); dir != null; dir = dir.Parent)
                if ((File.GetAttributes(dir.FullName) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("游戏路径包含重解析点，已停止切换。");
            return root;
        }

        static bool Exists(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new IOException("配置路径指向了目录或链接，已停止切换。");
                return true;
            }
            catch (FileNotFoundException) { return false; }
        }

        static byte[] Bytes(string path)
        {
            if (!Exists(path)) throw new FileNotFoundException("缺少配置或备份。");
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (f.Length < 1 || f.Length > 2 * 1024 * 1024) throw new IOException("配置文件大小异常，已停止切换。");
                byte[] data = new byte[(int)f.Length];
                int pos = 0;
                while (pos < data.Length)
                {
                    int n = f.Read(data, pos, data.Length - pos);
                    if (n < 1) throw new EndOfStreamException();
                    pos += n;
                }
                return data;
            }
        }

        static Snapshot Read(string root)
        {
            var s = new Snapshot { State = BotState.Conflict };
            string io = GamePath.ForIO(root, 57); // longest sibling is the unique .tmp file
            string current = Path.Combine(io, Target), backup = Path.Combine(io, BackupName);
            bool saved = Exists(backup);
            if (!Exists(current))
            {
                if (!saved) s.State = BotState.Missing;
                return s;
            }
            byte[] actual = Bytes(current);
            s.Original = saved ? Bytes(backup) : actual;
            bool external;
            s.Modified = Patch(s.Original, out external);
            if (saved)
            {
                if (s.Modified != null && actual.SequenceEqual(s.Modified)) s.State = BotState.Managed;
            }
            else if (external) s.State = BotState.External;
            else if (s.Modified != null) s.State = BotState.Normal;
            return s;
        }

        static void Apply(string csgo, bool enable)
        {
            using (var mutex = new Mutex(false, @"Local\Hideout.CS2.GameInfo.v1"))
            {
                bool locked = false;
                try
                {
                    try { locked = mutex.WaitOne(1000); } catch (AbandonedMutexException) { locked = true; }
                    if (!locked) throw new IOException("另一窗口正在切换配置，请稍后再试。");
                    string root = Root(csgo);
                    Snapshot s = Read(root);
                    if (s.State == BotState.External) throw new InvalidOperationException("配置由其他面板管理，请先用原面板切回普通模式。");
                    if (s.State == BotState.Missing) throw new IOException("未找到 CS2 的 gameinfo.gi。");
                    if (s.State == BotState.Conflict) throw new InvalidOperationException(Warning);
                    if (!enable && s.State == BotState.Normal) return;
                    if (enable && s.State == BotState.Managed) throw new InvalidOperationException("已启用增强配置，请先恢复。");
                    Swap(root, s, enable);
                }
                finally { if (locked) mutex.ReleaseMutex(); }
            }
        }

        // File.Replace saves the exact displaced file in the same NTFS operation.
        // Verify that file too, in case another writer raced the final comparison.
        static void Swap(string root, Snapshot s, bool enable)
        {
            string io = GamePath.ForIO(root, 57); // longest sibling is the unique .tmp file
            string current = Path.Combine(io, Target), backup = Path.Combine(io, BackupName);
            string stage = Path.Combine(io, "gameinfo.gi.hideout-" + Guid.NewGuid().ToString("N") + ".tmp");
            string source = enable ? stage : backup, displaced = enable ? backup : stage;
            byte[] before = enable ? s.Original : s.Modified, after = enable ? s.Modified : s.Original;
            bool created = false;
            try
            {
                if (enable)
                {
                    using (var f = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        f.Write(after, 0, after.Length);
                        f.Flush(true);
                    }
                }
                Root(root);
                if (Exists(displaced) || !Bytes(source).SequenceEqual(after) || !Bytes(current).SequenceEqual(before))
                    throw new InvalidOperationException(Warning);
                File.Replace(source, current, displaced);
                created = false;
                if (!Bytes(current).SequenceEqual(after)) throw new InvalidOperationException(Warning);
                if (!Bytes(displaced).SequenceEqual(before))
                {
                    if (!Exists(source) && Bytes(current).SequenceEqual(after))
                        File.Replace(displaced, current, source);
                    throw new InvalidOperationException(Warning);
                }
                if (!enable) File.Delete(stage);
            }
            finally
            {
                if (created)
                {
                    try { if (Exists(stage)) File.Delete(stage); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        // The one-byte encoding keeps unknown characters, BOMs and line endings intact.
        // Parse Valve's key/value grammar, ignoring quoted braces and // comments.
        static byte[] Patch(byte[] original, out bool external)
        {
            external = false;
            Encoding raw = Encoding.GetEncoding(28591);
            string text = raw.GetString(original);
            if (text.IndexOf('\0') >= 0 || text.Contains(Marker) || original.Length > 2 * 1024 * 1024 - 256) return null;
            int pos = text.StartsWith("\u00ef\u00bb\u00bf", StringComparison.Ordinal) ? 3 : 0;
            var stack = new List<string>();
            string key = null;
            int target = -1, keyPos = -1, roots = 0, fileSystems = 0, paths = 0;
            while (pos < text.Length)
            {
                char c = text[pos];
                if (" \t\r\n".IndexOf(c) >= 0) { ++pos; continue; }
                if (c == '/' && pos + 1 < text.Length && text[pos+1] == '/')
                {
                    while (pos < text.Length && text[pos] != '\n') ++pos;
                    continue;
                }
                if (c == '{')
                {
                    if (key == null || stack.Count >= 80) return null;
                    if (stack.Count == 0 && (key != "gameinfo" || ++roots > 1)) return null;
                    if (stack.Count == 1 && key == "filesystem" && ++fileSystems > 1) return null;
                    if (key == "searchpaths" && (stack.Count != 2 || stack[1] != "filesystem" || ++paths > 1)) return null;
                    if (stack.Count == 3 && stack[2] == "searchpaths") return null;
                    stack.Add(key); key = null; ++pos; continue;
                }
                if (c == '}')
                {
                    if (key != null || stack.Count == 0) return null;
                    stack.RemoveAt(stack.Count - 1); ++pos; continue;
                }
                int start = pos;
                string word;
                if (c == '"')
                {
                    ++pos;
                    while (pos < text.Length && text[pos] != '"')
                    {
                        if (text[pos] == '\\') ++pos;
                        ++pos;
                    }
                    if (pos >= text.Length) return null;
                    word = text.Substring(start+1, pos-start-1);
                    ++pos;
                }
                else
                {
                    if (c == '#' || c == '[' || (c == '/' && pos+1 < text.Length && text[pos+1] == '*')) return null;
                    while (pos < text.Length && " \r\n\t{}\"".IndexOf(text[pos]) < 0) ++pos;
                    word = text.Substring(start, pos-start);
                }
                word = word.ToLowerInvariant();
                if (key == null) { key = word; keyPos = start; continue; }
                if (stack.Count == 0 || key == "searchpaths") return null;
                if (stack.Count == 3 && stack[2] == "searchpaths")
                {
                    if (word.Contains("metamod") || word.Contains("botprofile.vpk")) external = true;
                    if (key == "game" && word == "csgo")
                    {
                        if (target >= 0) return null;
                        target = keyPos;
                    }
                }
                key = null;
            }
            if (stack.Count != 0 || key != null || target < 0 || external) return null;
            int line = text.LastIndexOf('\n', target) + 1;
            if (line == 0) return null;
            string indent = text.Substring(line, target - line);
            if (indent.Trim(' ', '\t').Length != 0) return null;
            string nl = line >= 2 && text[line-2] == '\r' ? "\r\n" : "\n";
            string digest;
            using (var sha = SHA256.Create()) digest = BitConverter.ToString(sha.ComputeHash(original)).Replace("-", "");
            string insert = indent + "Game\tcsgo/overrides/botprofile.vpk " + Marker + digest + nl +
                            indent + "Game\tcsgo/addons/metamod" + nl;
            return raw.GetBytes(text.Insert(line, insert));
        }
    }
}
