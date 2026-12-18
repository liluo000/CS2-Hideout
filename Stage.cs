using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace Hideout
{
    // A directory rename publishes the two files together while CS2 is closed.
    // The empty sibling of gameinfo.gi acts as a recovery receipt. Its name binds
    // both files to this build and this specific session without retaining the key.
    internal static class Stage
    {
        const string Target = @"addons\counterstrikesharp\plugins\HideoutRoom";
        const string Library = "HideoutRoom.dll", Token = ".session", Prefix = ".hideout-v4-";
        const string Conflict = "临时插件目录或文件与本次安装不匹配，已保留现场。请检查 HideoutRoom 目录和游戏更新。";
        const string Link = "插件路径含有链接或类型不符，已停止更改。";
        const string Busy = "另一窗口正在管理私房插件，请稍后再试。";

        [DllImport("kernel32.dll", EntryPoint="CreateDirectoryW", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool CreateDirectoryExclusive(string path, IntPtr security);

        static string Base(string root)
        {
            if (String.IsNullOrWhiteSpace(root) || !Regex.IsMatch(root, @"\A[A-Za-z]:[\\/][^:]"))
                throw new IOException("未找到本地游戏目录。");
            string path = Path.GetFullPath(root).TrimEnd('\\');
            if (path.Length < 4 || new DriveInfo(path.Substring(0,3)).DriveType == DriveType.Network)
                throw new IOException("请选择本地游戏目录。");
            // Move must use the same drive syntax for both ends. Reserve
            // the full receipt, staging directory and filename together.
            int receiptLength = 1 + Prefix.Length + 24 + 1 + 24;
            return GamePath.ForIO(path, receiptLength + @"\room\".Length + Library.Length);
        }
        public static string Location(string root) { return Path.Combine(Base(root), Target); }

        static bool Exists(string path, bool directory)
        {
            try
            {
                var a = File.GetAttributes(path);
                if ((a & FileAttributes.ReparsePoint)!=0 || ((a & FileAttributes.Directory)!=0)!=directory)
                    throw new IOException(Link);
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }
        static bool DirectoryTree(string path)
        {
            var up = Directory.GetParent(path);
            return (up == null || DirectoryTree(up.FullName)) && Exists(path,true);
        }
        static string[] Receipts(string root)
        {
            return Directory.GetFileSystemEntries(root,Prefix+"*")
                .Where(x=>Regex.IsMatch(Path.GetFileName(x), @"\A\.hideout-v4-[A-Fa-f0-9]{24}-[A-Fa-f0-9]{24}\z",
                    RegexOptions.CultureInvariant|RegexOptions.IgnoreCase)).ToArray();
        }
        public static bool Present(string root)
        {
            if (String.IsNullOrWhiteSpace(root)) return false;
            try
            {
                string path = Base(root);
                return DirectoryTree(path) && (Receipts(path).Length!=0 || DirectoryTree(Path.Combine(path, Target)));
            }
            catch (Exception) { return true; } // A link or access error must not look safe to overwrite.
        }
        static string Id(byte[] value)
        {
            using (var hash=SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(value),0,12).Replace("-","");
        }
        static void Locked(byte[] dll, Action action)
        {
            if (dll==null || dll.Length==0 || dll.Length>32*1024*1024)
                throw new InvalidOperationException("私房插件资源缺失或大小异常。");
            using (var mutex = new Mutex(false, @"Local\Hideout.CS2.RoomStage.v4"))
            {
                bool held=false;
                try
                {
                    try { held = mutex.WaitOne(2000); } catch (AbandonedMutexException) { held=true; }
                    if (!held) throw new IOException(Busy);
                    action();
                }
                finally { if (held) mutex.ReleaseMutex(); }
            }
        }
        static void CreateNew(string directory, string name, byte[] content)
        {
            if (!DirectoryTree(directory)) throw new IOException(Conflict);
            using (var file = new FileStream(Path.Combine(directory,name),FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                file.Write(content,0,content.Length);
                file.Flush(true);
            }
        }
        static bool Check(string folder,string name,byte[] dll,string receipt)
        {
            string path = Path.Combine(folder,name);
            if (!DirectoryTree(folder) || !Exists(path,false)) return false;
            int length = name==Library ? dll.Length : 64;
            byte[] data = new byte[length];
            using (var file = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if (file.Length!=length) throw new IOException(Conflict);
                for (int pos=0; pos<length; )
                {
                    int n = file.Read(data,pos,length-pos);
                    if (n==0) throw new IOException(Conflict);
                    pos+=n;
                }
            }
            if (name==Library ? !data.SequenceEqual(dll) : !receipt.EndsWith("-"+Id(data),StringComparison.OrdinalIgnoreCase))
                throw new IOException(Conflict);
            return true;
        }
        public static void Install(string root, byte[] dll, string key)
        {
            if (key==null || !Regex.IsMatch(key,@"\A[a-fA-F0-9]{64}\z"))
                throw new InvalidOperationException("本次会话密钥不符合要求。");
            Locked(dll,delegate {
                var path=Base(root);
                var location=Path.Combine(path, Target);
                if (!DirectoryTree(Path.GetDirectoryName(location)))
                    throw new IOException("未找到 CounterStrikeSharp 的 plugins 目录。");
                if (Exists(location,true) || Receipts(path).Length!=0)
                    throw new IOException("已有 HideoutRoom 目录或残余备份。请先恢复上次配置。");
                byte[] token=Encoding.ASCII.GetBytes(key);
                var receipt=Path.Combine(path, Prefix+Id(dll)+"-"+Id(token));
                var pending=Path.Combine(receipt,"room");
                if (!CreateDirectoryExclusive(receipt,IntPtr.Zero)) throw new IOException("无法创建临时插件目录，请检查文件权限。");
                try
                {
                    if (!DirectoryTree(receipt) || !CreateDirectoryExclusive(pending,IntPtr.Zero))
                        throw new IOException("无法创建插件暂存目录。");
                    CreateNew(pending,Token,token);
                    CreateNew(pending,Library,dll);
                    if (!Check(pending,Library,dll,receipt) || !Check(pending,Token,dll,receipt) ||
                        Directory.GetFileSystemEntries(pending).Length!=2 ||
                        !DirectoryTree(Path.GetDirectoryName(location)) || Exists(location,true))
                        throw new IOException(Conflict);
                    Directory.Move(pending,location);
                }
                catch
                {
                    // Never clean the publication path on failure. It might be a newcomer.
                    try { Clean(pending,dll,receipt); Empty(receipt); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    throw;
                }
            });
        }
        static void Empty(string path)
        {
            if (DirectoryTree(path) && Directory.GetFileSystemEntries(path).Length==0)
                Directory.Delete(path,false);
        }
        static void Clean(string directory,byte[] dll,string receipt)
        {
            if (!DirectoryTree(directory)) return;
            // Verify both before removing either. A failed removal can be retried with
            // either file absent. The plugin DLL is always the first to be removed.
            Check(directory,Library,dll,receipt);
            Check(directory,Token,dll,receipt);
            foreach (string name in new[]{Library,Token})
                if (Check(directory,name,dll,receipt)) File.Delete(Path.Combine(directory,name));
            Empty(directory);
        }
        public static void Remove(string root, byte[] dll)
        {
            Locked(dll,delegate {
                string path=Base(root);
                if (!DirectoryTree(path)) return;
                string location=Path.Combine(path, Target);
                bool found=DirectoryTree(location);
                var receipts=Receipts(path);
                if (!found && receipts.Length==0) return;
                if (receipts.Length!=1 || !Path.GetFileName(receipts[0]).StartsWith(Prefix+Id(dll)+"-",StringComparison.OrdinalIgnoreCase))
                    throw new IOException(Conflict);
                string receipt=receipts[0], pending=Path.Combine(receipt,"room");
                if (!DirectoryTree(receipt)) throw new IOException(Conflict);
                bool staging=DirectoryTree(pending);
                if (found && staging) throw new IOException(Conflict);
                if (found) Clean(location,dll,receipt);
                if (staging) Clean(pending,dll,receipt);
                Empty(receipt);
                if (DirectoryTree(receipt) || DirectoryTree(location))
                    throw new IOException("已保留无法确认归属的额外文件，请检查临时插件目录。");
            });
        }
    }
}
