using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Hideout
{
    // An immutable-by-convention snapshot. No Steam login, network, or game process access.
    internal sealed class SteamScan
    {
        public string SteamExe = "";
        public string Cs2Exe = "";
        public Dictionary<string, string> Maps = new Dictionary<string, string>(StringComparer.Ordinal);

        public static bool Running(string name)
        {
            if (String.IsNullOrWhiteSpace(name)) return false;
            try
            {
                Process[] found = Process.GetProcessesByName(name);
                foreach (Process p in found) p.Dispose();
                return found.Length != 0;
            }
            catch (Exception) { return false; }
        }

        public static SteamScan Read()
        {
            try
            {
                const string user = @"HKEY_CURRENT_USER\Software\Valve\Steam";
                const string machine = @"HKEY_LOCAL_MACHINE\Software\Valve\Steam";
                return ReadFrom(Reg(user, "SteamExe"), Reg(user, "SteamPath"),
                    Reg(machine, "InstallPath"),
                    Reg(@"HKEY_LOCAL_MACHINE\Software\WOW6432Node\Valve\Steam", "InstallPath"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"));
            }
            catch (Exception) { return new SteamScan(); }
        }

        private static string Reg(string key, string name)
        {
            try { return Registry.GetValue(key, name, "") as string ?? ""; }
            catch (Exception) { return ""; }
        }

        private static string LocalRoot(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            string path = value.Trim().Trim('"').Replace('/', '\\');
            if (!Regex.IsMatch(path, @"^[A-Za-z]:\\")) return null;
            string full = Path.GetFullPath(path);
            if (new DriveInfo(full.Substring(0, 3)).DriveType == DriveType.Network) return null;
            return full.Length > 3 ? full.TrimEnd('\\') : full;
        }

        // Also usable against fixture libraries without modifying the user's registry.
        internal static SteamScan ReadFrom(params string[] candidates)
        {
            var result = new SteamScan();
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                try
                {
                    string root = LocalRoot(candidate);
                    if (root == null) continue;
                    if (String.Equals(Path.GetFileName(root), "steam.exe", StringComparison.OrdinalIgnoreCase))
                        root = Path.GetDirectoryName(root);
                    if (!roots.Add(root) || !Directory.Exists(root)) continue;
                    string exe = Path.Combine(root, "steam.exe");
                    if (result.SteamExe.Length == 0 && File.Exists(exe)) result.SteamExe = exe;
                    libraries.Add(root);
                    foreach (var entry in Pairs(Path.Combine(root, "steamapps", "libraryfolders.vdf")))
                    {
                        if (!String.Equals(entry.Key, "path", StringComparison.OrdinalIgnoreCase) &&
                            !Regex.IsMatch(entry.Key, @"^[0-9]+$")) continue;
                        try
                        {
                            string lib = LocalRoot(entry.Value);
                            if (lib != null) libraries.Add(lib);
                        }
                        catch (Exception) { /* Ignore a bad path, keep the other libraries. */ }
                    }
                }
                catch (Exception) { /* A stale registry entry must not hide other installs. */ }
            }
            foreach (string lib in libraries)
            {
                string apps = Path.Combine(lib, "steamapps");
                try
                {
                    string folder = Value(Pairs(Path.Combine(apps, "appmanifest_730.acf")), "installdir");
                    foreach (string dir in new[] { folder, "Counter-Strike Global Offensive" })
                    {
                        if (result.Cs2Exe.Length != 0) break;
                        if (dir.Length == 0 || dir == "." || dir == ".." ||
                            dir.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
                        string game = Path.Combine(apps, "common", dir, @"game\bin\win64\cs2.exe");
                        if (File.Exists(game)) result.Cs2Exe = game;
                    }
                }
                catch (Exception) { /* Keep checking workshop files in this library. */ }
                try
                {
                    string content = Path.Combine(apps, @"workshop\content\730");
                    if (!Directory.Exists(content)) continue;
                    foreach (string item in Directory.EnumerateDirectories(content))
                    {
                        try
                        {
                            string id = Path.GetFileName(item);
                            ulong numeric;
                            if (!UInt64.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out numeric) ||
                                numeric == 0 || id[0] == '0' || result.Maps.ContainsKey(id)) continue;
                            string title = MapTitle(item);
                            if (title.Length != 0) result.Maps.Add(id, title);
                        }
                        catch (Exception) { /* May be mid-download or removed by Steam. */ }
                    }
                }
                catch (Exception) { /* A library drive may be offline. */ }
            }
            return result;
        }

        // Read just quoted scalar pairs. Nested VDF blocks do not need to be materialized.
        private static readonly Regex Pair = new Regex(
            @"""(?<k>[^""\r\n]+)""\s+""(?<v>(?:[^""\\\r\n]|\\.)*)""",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        private static IEnumerable<KeyValuePair<string, string>> Pairs(string file)
        {
            if (!File.Exists(file)) yield break;
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs, Encoding.UTF8, true))
            {
                if (fs.Length > 1024 * 1024) yield break;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length > 8192 || line.TrimStart().StartsWith("//", StringComparison.Ordinal)) continue;
                    foreach (Match m in Pair.Matches(line))
                    {
                        string value = m.Groups["v"].Value.Replace(@"\\", @"\").Replace("\\\"", "\"");
                        yield return new KeyValuePair<string, string>(m.Groups["k"].Value, value);
                    }
                }
            }
        }

        private static string Value(IEnumerable<KeyValuePair<string, string>> values, string key)
        {
            foreach (var entry in values)
                if (String.Equals(entry.Key, key, StringComparison.OrdinalIgnoreCase)) return entry.Value;
            return "";
        }

        private static string MapTitle(string item)
        {
            // A global workshop directory can also contain guides, assets or legacy CS:GO .bin files.
            foreach (string file in Directory.EnumerateFiles(item, "*.vpk"))
            {
                string stem = Path.GetFileNameWithoutExtension(file);
                if (Regex.IsMatch(stem, @"_[0-9]{3,}$")) continue; // data chunk, not an index
                string map;
                try { map = MapInArchive(file); }
                catch (Exception) { continue; }
                if (String.IsNullOrWhiteSpace(map)) continue;
                string name = "";
                try { name = Value(Pairs(Path.Combine(item, "publish_data.txt")), "title"); }
                catch (Exception) { /* The internal map name is still useful. */ }
                name = CleanTitle(name);
                return name.Length != 0 ? name : CleanTitle(map);
            }
            return "";
        }

        private static string CleanTitle(string text)
        {
            string name = Regex.Replace(text, @"[\p{Cc}\p{Cf}]", "").Trim();
            if (name.Length <= 160) return name;
            return name.Substring(0, Char.IsHighSurrogate(name[159]) ? 159 : 160);
        }

        private static string Token(byte[] bytes, ref int pos)
        {
            int end = Array.IndexOf(bytes, (byte)0, pos);
            if (end < 0 || end - pos > 4096) throw new InvalidDataException();
            string s = Encoding.UTF8.GetString(bytes, pos, end - pos);
            pos = end + 1;
            return s;
        }

        private static string MapInArchive(string file)
        {
            // Only the VPK directory tree is read, never the map payloads.
            byte[] tree;
            long inlineBytes;
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadUInt32() != 0x55AA1234u) return "";
                uint version = reader.ReadUInt32(), size = reader.ReadUInt32();
                if ((version != 1 && version != 2) || size == 0 || size > 16 * 1024 * 1024) return "";
                int header = version == 1 ? 12 : 28;
                inlineBytes = stream.Length - header - size;
                if (inlineBytes < 0) return "";
                if (version == 2)
                {
                    uint embedded = reader.ReadUInt32();
                    if (embedded > inlineBytes) return "";
                    inlineBytes = embedded;
                }
                stream.Position = header;
                tree = reader.ReadBytes((int)size);
                if (tree.Length != size) return "";
            }
            var parts = new Dictionary<int, long>();
            string map = "", ext, path, name;
            long largest = 0;
            int pos = 0;
            while ((ext = Token(tree, ref pos)).Length != 0)
            {
                bool mapType = ext.Equals("vpk", StringComparison.OrdinalIgnoreCase) ||
                               ext.Equals("vmap_c", StringComparison.OrdinalIgnoreCase);
                while ((path = Token(tree, ref pos)).Length != 0)
                {
                    bool isMap = mapType && path.Equals("maps", StringComparison.OrdinalIgnoreCase);
                    while ((name = Token(tree, ref pos)).Length != 0)
                    {
                        if (pos + 18 > tree.Length || BitConverter.ToUInt16(tree, pos + 16) != 0xffff) return "";
                        int pre = BitConverter.ToUInt16(tree, pos + 4);
                        int part = BitConverter.ToUInt16(tree, pos + 6);
                        long offset = BitConverter.ToUInt32(tree, pos + 8);
                        long length = BitConverter.ToUInt32(tree, pos + 12);
                        pos += 18 + pre;
                        if (pos > tree.Length) return "";
                        if (length != 0)
                        {
                            if (part == 0x7fff)
                            {
                                if (offset + length > inlineBytes) return "";
                            }
                            else
                            {
                                long end;
                                if (!parts.TryGetValue(part, out end) || end < offset + length)
                                    parts[part] = offset + length;
                                if (parts.Count > 1024) return "";
                            }
                        }
                        if (isMap && length + pre > largest)
                        {
                            map = name;
                            largest = length + pre;
                        }
                    }
                }
            }
            if (map.Length == 0) return "";
            string prefix = file.Substring(0, file.Length - (file.EndsWith("_dir.vpk", StringComparison.OrdinalIgnoreCase) ? 8 : 4));
            foreach (var part in parts)
            {
                var chunk = new FileInfo(prefix + "_" + part.Key.ToString("D3", CultureInfo.InvariantCulture) + ".vpk");
                if (!chunk.Exists || chunk.Length < part.Value) return "";
            }
            return map;
        }
    }
}
