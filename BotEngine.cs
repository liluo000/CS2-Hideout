using System;
using System.IO;
using System.Security.Cryptography;
using System.Diagnostics;

namespace Hideout
{
    // The only deployment payload is compiled into this executable.
    internal sealed class BotInstall
    {
        public string Root = "", Profile = "未识别", Problem = "";
        public BotState State = BotState.Missing;
        public bool Verified { get { return Problem == "" && Root.Length > 0; } }
        public const string Docs = "https://github.com/ed0ard/CS2-Bot-Improver/blob/main/docs/README.zh-CN.md";
        public static string DirectoryFor(string exe)
        {
            if (String.IsNullOrWhiteSpace(exe)) return "";
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe), @"..\..\csgo"));
        }
        static string Hash(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
            {
                if (file.Length > 32 * 1024 * 1024) return "";
                return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
            }
        }
        public static BotInstall Check(string root)
        {
            var b = new BotInstall { Root = root, State = BotSession.Inspect(root) };
            try
            {
                if (b.State == BotState.Missing) { b.Problem = "未找到 CS2 的 gameinfo.gi。"; return b; }
                using (var payload=typeof(BotInstall).Assembly.GetManifestResourceStream("Core.zip"))
                {
                    if(payload==null || payload.Length<1024)
                    { b.Problem="内置增强包不完整，请重新获取藏猫行动。";return b; }
                }
                string vpk = GamePath.Child(Path.GetFullPath(root), @"overrides\botprofile.vpk");
                if (!File.Exists(vpk)) { b.Profile = "混合"; return b; }
                switch (Hash(vpk))
                {
                    case "5e277dfb69a18533465783caabcee669e645ea6d9de923809d95ba72be0a0dc8": b.Profile = "极限"; break;
                    case "dc166b5f84dd74897896af40d8a5bf15f11abc2cc860713ab36ec0e5971f6490": b.Profile = "简单"; break;
                    case "912f0adc8a9e35bb9f95d9fe16337b22c7ad373c0eedb9afb9cfa3f5eaab4547": b.Profile = "混合"; break;
                    default: b.Profile = "自定义"; break;
                }
            }
            catch (Exception) { b.Problem = "暂时无法读取增强组件，退出游戏后按 F5 重试。"; }
            return b;
        }
    }

    // Own one confirmed private-game session. No startup option is saved in Steam.
    internal sealed class BotRun
    {
        public string Key {get;private set;}
        static byte[] Plugin()
        {
            using(var stream=typeof(BotRun).Assembly.GetManifestResourceStream("HideoutRoom.dll"))
            {
                if(stream==null)throw new InvalidOperationException("缺少内置私房插件。");
                using(var buf=new MemoryStream()){stream.CopyTo(buf);return buf.ToArray();}
            }
        }
        static void VerifyCore()
        {
            var asm=typeof(BotRun).Assembly;
            using(var zip=asm.GetManifestResourceStream("Core.zip"))
            using(var hash=new StreamReader(asm.GetManifestResourceStream("Core.sha256")))
            using(var sha=SHA256.Create())
            {
                if(zip==null || BitConverter.ToString(sha.ComputeHash(zip)).Replace("-","")!=hash.ReadToEnd().Trim())
                    throw new InvalidDataException("内置人机文件校验失败，请重新获取完整的程序。");
            }
        }
        readonly Desktop os;
        readonly Stopwatch waiting = new Stopwatch();
        public string Root { get; private set; }
        public bool Active { get { return !String.IsNullOrEmpty(Root); } }
        public bool SeenGame { get; private set; }
        public bool WaitingForLaunch { get { return Active && !SeenGame && waiting.IsRunning &&
            waiting.Elapsed < TimeSpan.FromMinutes(3); } }
        public BotRun(Desktop system) { os = system; }
        public void Start(string path, string steam, int arena=0, BotPlan initial=null, int profile=-1)
        {
            if (Active || os.GameOpen()) throw new InvalidOperationException("请先退出 CS2，再启动增强模式。");
            if (String.IsNullOrEmpty(steam)) throw new InvalidOperationException("请先安装并登录 Steam。");
            if (arena<0 || arena>=BotPlan.Codes.Length) throw new ArgumentException("地图无效。");
            if (Stage.Present(path) || Bundle.Present(path)) throw new InvalidOperationException("请先处理之前的临时插件。");
            byte[] raw=new byte[32];
            using(var random=RandomNumberGenerator.Create())random.GetBytes(raw);
            string session=BitConverter.ToString(raw).Replace("-","").ToLowerInvariant();
            if(initial!=null)
            {
                if(!initial.Enhanced || initial.Arena!=arena) throw new ArgumentException("启动方案与地图不匹配。");
                session=HideoutShared.RoomActions.Seed(session,initial.Code(),initial.Rotate);
            }
            var dll=Plugin();
            if(BotSession.Inspect(path)!=BotState.Normal)
                throw new InvalidOperationException("请先将游戏恢复到普通模式。");
            VerifyCore();
            Root = path; SeenGame = false;
            try
            {
                if (os.GameOpen()) throw new InvalidOperationException("CS2 已启动，退出后请先恢复配置。");
                Bundle.Install(path,profile);
                if (os.GameOpen()) throw new InvalidOperationException("CS2 已启动，退出后请先恢复配置。");
                Stage.Install(path,dll,session);
                if (os.GameOpen()) throw new InvalidOperationException("CS2 已启动，退出后请先恢复配置。");
                // Attach the two search paths only after files are complete.
                BotSession.Enable(path);
                if(os.GameOpen()) throw new InvalidOperationException("CS2 已启动，退出后请先恢复配置。");
                Key=session;
                os.PrivateLaunch(steam,BotPlan.Codes[arena],initial==null || initial.Mode==0);
                waiting.Restart();
            }
            catch
            {
                if (!os.GameOpen()) Stop(path);
                throw;
            }
        }
        public void Stop(string root)
        {
            if (os.GameOpen()) throw new InvalidOperationException("请先完全退出 CS2。");
            string path=Active ? Root : root;
            BotSession.Restore(path);
            if(Stage.Present(path))Stage.Remove(path,Plugin());
            if(Bundle.Present(path))Bundle.Remove(path);
            Key=null;
            waiting.Reset(); Root = null; SeenGame = false;
        }
        public bool ShouldRestore()
        {
            if (!Active) return false;
            if (os.GameOpen()) { SeenGame = true; return false; }
            return !WaitingForLaunch;
        }
        public bool Update()
        {
            if (!ShouldRestore()) return false;
            Stop(Root);
            return true;
        }
    }
}
