using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

// This build uses csc directly, without an SDK-generated target attribute.
// Opt into the 4.8 path parser before the first framework IO call.
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Hideout
{
    internal static class GamePath
    {
        // Only call after local-drive validation and normalization. The extended
        // syntax does not translate "/" or trim trailing spaces and dots.
        // Reserve the entire suffix for paths that get more components later.
        internal static string ForIO(string path, int suffix = 0)
        {
            if (path.Length + suffix < 248 || path.StartsWith(@"\\?\",StringComparison.Ordinal)) return path;
            if (path.Split('\\').Any(s => s.EndsWith(".",StringComparison.Ordinal) || s.EndsWith(" ",StringComparison.Ordinal)))
                throw new IOException("游戏目录名结尾含空格或句号，请检查路径。");
            return @"\\?\"+path;
        }
        internal static string Child(string root, string relative)
        {
            return ForIO(Path.Combine(root,relative.Replace('/','\\')));
        }
    }

    // The receipt is written before extraction, then atomically replaced once all
    // new files are ready. No game path is changed before this second commit.
    // Moving files within the same volume preserves both their identity and ACLs.
    internal static class Bundle
    {
        const string Receipt = ".hideout-core-v41", Cache = ".hideout-cache-";
        const string Profile = "overrides/botprofile.vpk";
        const string Plugins = "addons/counterstrikesharp/plugins/";
        const string Invalid = "内置组件压缩包损坏、缺少文件或含不支持的路径。";
        const string Conflict = "临时组件或备份已变化。请保留 .hideout-core-v41 和 .hideout-cache-*，检查文件后再恢复。";
        const string Unsafe = "游戏路径含链接或文件类型冲突，已停止更改。";
        static readonly string[] Settings = {"Low","Medium","High"};
        static readonly string[] Swappable = {
            "BotAI","BotAimImprover","BotBuy","BotControllerImpl","BotHiderImpl",
            "BotRandomizer","BotState","NadeSystem","RoundDamageRecap"
        };
        static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
        static readonly Regex Part = new Regex(@"\A(?:[a-zA-Z0-9_+-][a-zA-Z0-9_.+-]*|\.version)\z");
        static readonly Regex Device = new Regex(@"\A(?:aux|con|prn|nul|com[0-9]|lpt[0-9])(?:\.|\z)",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        const int MaxCount = 4096, MaxFile = 64*1024*1024;

        sealed class Item
        {
            internal string Name, Before = "", After;
            internal ZipArchiveEntry Entry;
        }
        sealed class Plan
        {
            internal string Root, Id;
            internal int Preparing;
            internal readonly List<string> Directories = new List<string>();
            internal readonly List<Item> Files = new List<Item>();
            internal string Marker { get { return GamePath.Child(Root,Receipt); } }
            internal string Folder { get { return GamePath.Child(Root,Cache+Id); } }
            internal string Temp(int i) { return GamePath.Child(Folder,i+".new"); }
            internal string Backup(int i) { return GamePath.Child(Folder,i+".old"); }
        }

        [DllImport("kernel32.dll", EntryPoint="CreateDirectoryW", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool CreateDirectoryExclusive(string path,IntPtr security);
        [StructLayout(LayoutKind.Sequential)]
        struct Details
        {
            public uint Attributes, Created1, Created2, Read1, Read2, Write1, Write2;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle,out Details info);

        static bool Exists(string path,bool directory)
        {
            try
            {
                var a=File.GetAttributes(path);
                if ((a & FileAttributes.ReparsePoint)!=0 || ((a & FileAttributes.Directory)!=0)!=directory)
                    throw new IOException(Unsafe);
                return true;
            }
            catch (DirectoryNotFoundException) { return false; }
            catch (FileNotFoundException) { return false; }
        }
        static bool Tree(string path)
        {
            var up=Directory.GetParent(path);
            return (up==null || Tree(up.FullName)) && Exists(path,true);
        }
        static string Base(string root)
        {
            if (String.IsNullOrWhiteSpace(root) || !Regex.IsMatch(root,@"\A[A-Za-z]:[\\/][^:]+\z"))
                throw new IOException("请指定本地游戏目录。");
            var path=Path.GetFullPath(root).TrimEnd('\\');
            if (path.Length<4 || new DriveInfo(path.Substring(0,3)).DriveType==DriveType.Network)
                throw new IOException("请指定本地游戏目录。");
            return path;
        }
        static void NewFolder(string path)
        {
            if (!Tree(Path.GetDirectoryName(path)) || !CreateDirectoryExclusive(path,IntPtr.Zero))
                throw new IOException("无法创建临时组件目录，请确认权限并检查文件冲突。");
        }
        static bool FileHere(string path)
        {
            return Tree(Path.GetDirectoryName(path)) && Exists(path,false);
        }
        static void Empty(string path)
        {
            if (Tree(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path,false);
        }
        static bool Valid(string name)
        {
            return name.Length<=200 && (name.StartsWith("addons/",StringComparison.OrdinalIgnoreCase) ||
                Same.Equals(name,Profile) || Settings.Any(s=>Same.Equals(name,"overrides/"+s+"/botprofile.vpk"))) &&
                name.Split('/').All(s=>Part.IsMatch(s) && !s.EndsWith(".") && !Device.IsMatch(s));
        }
        static bool CanSwap(string name)
        {
            return Same.Equals(name,Profile) || Swappable.Any(n=>Same.Equals(name,Plugins+n+"/"+n+".dll"));
        }
        static string Digest(Stream input)
        {
            using(var sha=new SHA256CryptoServiceProvider())
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
        }
        static string Identity(FileStream file)
        {
            Details info;
            if (!GetFileInformationByHandle(file.SafeFileHandle,out info)) throw new IOException(Conflict);
            return info.Volume.ToString("X8")+info.IndexHigh.ToString("X8")+info.IndexLow.ToString("X8");
        }
        // Matching contents alone would also match a newly supplied user file.
        static string Fingerprint(string path)
        {
            using(var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if (file.Length>MaxFile) throw new IOException("组件文件过大，请检查 "+Path.GetFileName(path));
                return Identity(file)+Digest(file);
            }
        }
        static bool Matches(string path,string expected)
        {
            using(var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                return file.Length<=MaxFile && expected.StartsWith(Identity(file),StringComparison.Ordinal)
                    && expected.Substring(24)==Digest(file);
        }
        static void RuntimeFolders(string root,Dictionary<string,ZipArchiveEntry> entries)
        {
            // A newer framework or host in a different version folder can win
            // runtime resolution even if there is no direct filename collision.
            const string prefix="addons/counterstrikesharp/dotnet/";
            foreach (var part in new[]{"host/fxr/","shared/Microsoft.NETCore.App/","shared/Microsoft.AspNetCore.App/"})
            {
                string subtree=prefix+part;
                var expected=entries.Keys.FirstOrDefault(s=>s.StartsWith(subtree,StringComparison.OrdinalIgnoreCase));
                if (expected==null) continue;
                Version required;
                if (!Version.TryParse(expected.Substring(subtree.Length).Split('/')[0],out required))
                    throw new InvalidDataException(Invalid);
                var folder=GamePath.Child(root,subtree.TrimEnd('/'));
                if (!Tree(folder)) continue;
                foreach (string dir in Directory.EnumerateDirectories(folder))
                {
                    Version found;
                    if (!Version.TryParse(Path.GetFileName(dir),out found)) continue;
                    if (!Exists(dir,true) || found>required)
                        throw new IOException("已有更高版本的 .NET 运行时目录，已保留现有安装。");
                }
            }
        }
        static void Extract(Plan plan,int index)
        {
            var job=plan.Files[index];
            if (!Tree(plan.Folder)) throw new IOException(Conflict);
            using(var src=job.Entry.Open())
            using(var file=new FileStream(plan.Temp(index),FileMode.CreateNew,FileAccess.Write,FileShare.None,65536))
            using(var sha=new SHA256CryptoServiceProvider())
            using(var sink=new CryptoStream(file,sha,CryptoStreamMode.Write))
            {
                var id=Identity(file);
                var buf=new byte[65536];
                long remaining=job.Entry.Length;
                int n;
                while ((n=src.Read(buf,0,buf.Length))!=0)
                {
                    if ((remaining-=n)<0) throw new InvalidDataException(Invalid);
                    sink.Write(buf,0,n);
                }
                if (remaining!=0) throw new InvalidDataException(Invalid);
                sink.FlushFinalBlock();
                job.After=id+BitConverter.ToString(sha.Hash).Replace("-","");
            }
        }
        static Plan Inspect(string root,int profile,ZipArchive archive)
        {
            if (profile < -1 || profile >= Settings.Length) throw new InvalidOperationException("无效的人机档位。");
            var plan=new Plan {Root=root,Id=Guid.NewGuid().ToString("N")};
            var entries=new Dictionary<string,ZipArchiveEntry>(Same);
            long size=0;
            foreach(var entry in archive.Entries)
            {
                var name=entry.FullName.Replace('\\','/');
                if (!Valid(name) || entries.ContainsKey(name) || entries.Count>=MaxCount ||
                    entry.Length<0 || entry.Length>MaxFile || (size+=entry.Length)>512L*1024*1024 ||
                    (entry.ExternalAttributes & 0x400)!=0 || ((entry.ExternalAttributes>>28)&15)==10)
                    throw new InvalidDataException(Invalid);
                entries.Add(name,entry);
            }
            string selected=profile<0 && entries.ContainsKey(Profile) ? Profile :
                "overrides/"+Settings[profile<0 ? 1 : profile]+"/botprofile.vpk";
            if (!entries.ContainsKey(selected) || !entries.Keys.Any(n=>n.StartsWith("addons/",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException(Invalid);
            RuntimeFolders(root,entries);
            var dirs=new HashSet<string>(Same);
            foreach(var pair in entries)
            {
                string name=pair.Key;
                if (name.StartsWith("overrides/",StringComparison.OrdinalIgnoreCase))
                {
                    if (!Same.Equals(name,selected)) continue;
                    name=Profile;
                }
                var job=new Item { Name=name, Entry=pair.Value };
                string file=GamePath.Child(root,name);
                if (FileHere(file))
                {
                    string ext=Path.GetExtension(name);
                    bool binary=Same.Equals(ext,".dll") || Same.Equals(ext,".exe") || Same.Equals(ext,".version");
                    // Keep the existing configurations, translations and default profile.
                    if (!binary && !(profile>=0 && Same.Equals(name,Profile))) continue;
                    string before=Fingerprint(file);
                    using(var src=job.Entry.Open()) if (before.Substring(24)==Digest(src)) continue;
                    if (!CanSwap(name)) throw new IOException(Path.GetFileName(name)+" 与内置框架或原生插件版本冲突，已保留现有安装。");
                    job.Before=before;
                }
                for (int i=name.IndexOf('/'); i>=0; i=name.IndexOf('/',i+1))
                {
                    string part=name.Substring(0,i);
                    if (entries.ContainsKey(part)) throw new InvalidDataException(Invalid);
                    if (dirs.Add(part) && !Tree(GamePath.Child(root,part))) plan.Directories.Add(part);
                }
                plan.Files.Add(job);
            }
            return plan;
        }

        // DPAPI protects the complete write-ahead plan, including all original
        // hashes and volume/file IDs. Bind it to this account and this game path.
        static byte[] Context(string root) { return Encoding.UTF8.GetBytes(Receipt+"|"+root.ToUpperInvariant()); }
        static void Save(Plan plan,bool ready)
        {
            var text=new StringBuilder(plan.Id).Append('\t').Append(ready ? 0 : plan.Files.Count);
            if (ready)
            {
                foreach(var dir in plan.Directories) text.Append('\n').Append(dir);
                foreach(var job in plan.Files)
                    text.Append('\n').Append(job.Name).Append('\t').Append(job.After).Append('\t').Append(job.Before);
            }
            var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(text.ToString()),Context(plan.Root),DataProtectionScope.CurrentUser);
            string tmp=ready ? GamePath.Child(plan.Folder,"next") : GamePath.Child(plan.Root,Receipt+"-"+plan.Id);
            if (!Tree(Path.GetDirectoryName(tmp))) throw new IOException(Unsafe);
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                f.Write(bytes,0,bytes.Length);
                f.Flush(true);
            }
            if (ready)
            {
                if (!FileHere(plan.Marker) || Load(plan.Root).Id!=plan.Id) throw new IOException(Conflict);
                File.Replace(tmp,plan.Marker,null);
            }
            else
            {
                try { File.Move(tmp,plan.Marker); }
                catch { if (FileHere(tmp) && File.ReadAllBytes(tmp).SequenceEqual(bytes)) File.Delete(tmp); throw; }
            }
        }
        static Plan Load(string root)
        {
            string path=GamePath.Child(root,Receipt);
            if (!FileHere(path) || new FileInfo(path).Length>4*1024*1024) throw new IOException(Conflict);
            byte[] plain;
            try { plain=ProtectedData.Unprotect(File.ReadAllBytes(path),Context(root),DataProtectionScope.CurrentUser); }
            catch (CryptographicException ex) { throw new IOException(Conflict,ex); }
            var lines=Encoding.UTF8.GetString(plain).Split('\n');
            var header=lines[0].Split('\t');
            var plan=new Plan {Root=root, Id=header[0]};
            if (header.Length!=2 || !Regex.IsMatch(plan.Id,@"\A[a-f0-9]{32}\z") ||
                !Int32.TryParse(header[1],out plan.Preparing) || plan.Preparing<0 || plan.Preparing>MaxCount)
                throw new IOException(Conflict);
            for (int i=1; i<lines.Length; i++)
            {
                var fields=lines[i].Split('\t');
                string name=fields[0];
                if (fields.Length==1 && (Same.Equals(name,"addons") || Same.Equals(name,"overrides") ||
                    (name.StartsWith("addons/",StringComparison.OrdinalIgnoreCase) && Valid(name))))
                    plan.Directories.Add(name);
                else if (fields.Length==3 && Valid(name) && fields[1].Length==88 &&
                    (fields[2]=="" || (CanSwap(name) && fields[2].Length==88)))
                    plan.Files.Add(new Item {Name=name,After=fields[1],Before=fields[2]});
                else throw new IOException(Conflict);
            }
            return plan;
        }
        static void Deploy(Plan plan)
        {
            NewFolder(plan.Folder);
            for (int i=0;i<plan.Files.Count;i++) Extract(plan,i);
            Save(plan,true);
            foreach(var dir in plan.Directories) NewFolder(GamePath.Child(plan.Root,dir));
            for (int i=0;i<plan.Files.Count;i++)
            {
                var job=plan.Files[i];
                string file=GamePath.Child(plan.Root,job.Name),temp=plan.Temp(i);
                if (!FileHere(temp) || !Matches(temp,job.After) || !Tree(Path.GetDirectoryName(file)))
                    throw new IOException(Conflict);
                if (job.Before!="")
                {
                    if (!Exists(file,false) || !Matches(file,job.Before)) throw new IOException(Conflict);
                    File.Move(file,plan.Backup(i));
                }
                File.Move(temp,file); // no overwrite, even if another program just populated it
            }
        }
        static void Recover(Plan plan,int i)
        {
            var job=plan.Files[i];
            string file=GamePath.Child(plan.Root,job.Name),backup=plan.Backup(i),temp=plan.Temp(i);
            bool staged=FileHere(temp),saved=FileHere(backup),live=FileHere(file);
            if (staged && !Matches(temp,job.After)) throw new IOException(Conflict);
            if (saved)
            {
                if (job.Before=="" || !Matches(backup,job.Before)) throw new IOException(Conflict);
                if (live)
                {
                    if (!staged && Matches(file,job.After)) File.Delete(file);
                    else
                    {
                        // Keep a changed override outside plugins so the loader cannot pick it up.
                        var keep=GamePath.Child(plan.Root,".hideout-preserved-"+plan.Id);
                        if (!Tree(keep)) NewFolder(keep);
                        File.Move(file,GamePath.Child(keep,Path.GetFileName(file)));
                    }
                }
                if (!Tree(Path.GetDirectoryName(file)) || !FileHere(backup)) throw new IOException(Conflict);
                File.Move(backup,file);
            }
            else if (job.Before!="")
            {
                if (!live || !Matches(file,job.Before)) throw new IOException(Conflict);
            }
            else if (!staged && live && Matches(file,job.After)) File.Delete(file);
            if (staged && FileHere(temp)) File.Delete(temp);
        }
        static void Undo(string root)
        {
            if (!FileHere(GamePath.Child(root,Receipt))) return;
            var plan=Load(root);
            // An interrupted extraction has never modified a target. Only its
            // numbered temporary slots and unfinished second receipt are ours.
            if (plan.Preparing!=0)
            {
                for (int i=0;i<plan.Preparing;i++) if (FileHere(plan.Temp(i))) File.Delete(plan.Temp(i));
                string next=GamePath.Child(plan.Folder,"next");
                if (FileHere(next)) File.Delete(next);
            }
            // If a backup was damaged, leave the entire active installation
            // intact so the user can repair the backup and retry recovery.
            for (int i=0;i<plan.Files.Count;i++)
            {
                var job=plan.Files[i];
                if (job.Before=="") continue;
                string original=FileHere(plan.Backup(i)) ? plan.Backup(i) : GamePath.Child(root,job.Name);
                if (!FileHere(original) || !Matches(original,job.Before)) throw new IOException(Conflict);
            }
            for (int i=plan.Files.Count-1;i>=0;i--) Recover(plan,i);
            for (int i=plan.Directories.Count-1;i>=0;i--) Empty(GamePath.Child(root,plan.Directories[i]));
            Empty(plan.Folder);
            if (Tree(plan.Folder) || Load(root).Id!=plan.Id) throw new IOException(Conflict);
            File.Delete(plan.Marker);
        }
        static void Locked(Action action)
        {
            using(var mutex=new Mutex(false,@"Local\Hideout.CS2.Core.v41"))
            {
                bool held=false;
                try
                {
                    try { held=mutex.WaitOne(2000); } catch(AbandonedMutexException) { held=true; }
                    if (!held) throw new IOException("另一窗口正在切换增强组件，请稍后重试。");
                    action();
                }
                finally { if (held) mutex.ReleaseMutex(); }
            }
        }
        public static bool Present(string root)
        {
            if (String.IsNullOrWhiteSpace(root)) return false;
            try { return FileHere(GamePath.Child(Base(root),Receipt)); }
            catch (Exception) { return true; }
        }
        public static void Remove(string root) { Locked(delegate { Undo(Base(root)); }); }
        public static void Install(string root) { Install(root,-1); }
        public static void Install(string root,int profile)
        {
            using(var input=typeof(Bundle).Assembly.GetManifestResourceStream("Core.zip"))
            {
                if (input==null) throw new InvalidOperationException("缺少内置增强组件。");
                Install(root,profile,input);
            }
        }
        internal static void Install(string root,int profile,Stream input)
        {
            Locked(delegate {
                root=Base(root);
                if (!Tree(root)) throw new DirectoryNotFoundException("找不到游戏目录。");
                if (Exists(GamePath.Child(root,Receipt),false)) throw new IOException("请先恢复上次的增强组件。");
                using(var archive=new ZipArchive(input,ZipArchiveMode.Read,true))
                {
                    var plan=Inspect(root,profile,archive);
                    if (Exists(plan.Folder,true)) throw new IOException(Conflict);
                    Save(plan,false);
                    try { Deploy(plan); }
                    catch { Undo(root); throw; }
                }
            });
        }
    }
}
