using System;
using System.IO;
using System.Security.Cryptography;
using System.Diagnostics;

namespace Hideout
{
    // No downloaded binaries are bundled or executed by this program. Hashes refer to
    // the upstream Windows v1.4.10 release (CS2BotImprover.zip SHA-256 8f6013be...9028b515).
    internal sealed class BotInstall
    {
        public string Root = "", Profile = "未识别", Problem = "";
        public BotState State = BotState.Missing;
        public bool Verified { get { return Problem == "" && Root.Length > 0; } }
        public const string Docs = "https://github.com/ed0ard/CS2-Bot-Improver/blob/main/docs/README.zh-CN.md";
        public const string Release = "https://github.com/ed0ard/CS2-Bot-Improver/releases/tag/v1.4.10";
        const string plugins = "addons/counterstrikesharp/plugins/";
        static readonly string[,] components = {
            {"addons/metamod/bin/win64/server.dll","bbfe971cb1f6e7cefaa5d588b0a0f7a21bc30ad8dc4c0b10f6b2e51d3081171e"},
            {"addons/metamod/bin/win64/metamod.2.cs2.dll","73e5edda9b63894e5a288afd59c39e7de4dd4a4a3565ed2cf7b525c576ebdcdc"},
            {"addons/counterstrikesharp/bin/win64/counterstrikesharp.dll","dba4ff1ac77816873dff4a17c9f1c4fd35cf08c9df4104cd3e7c73208bc12bb8"},
            {"addons/BotController/bin/win64/BotController.dll","e6ae3152a6fd50eb1cb336a438653f1d5cf2c73d873abda74798499e3167cf67"},
            {"addons/BotVision/bin/win64/BotVision.dll","1a6bac379a2be37ff83799937d1762d3813af8810dad65d77642d1197ee4f89a"},
            {plugins+"BotAI/BotAI.dll","254ffbf27470e0cd4971fe0c57d94732ce467ac6c03c76b43a414527112a5fab"},
            {plugins+"BotAimImprover/BotAimImprover.dll","ceb90a88fe0137ef15da14d461ec63627c24ddad08a4987f7491e2c827603ad2"},
            {plugins+"BotBuy/BotBuy.dll","a778c841ee82cc7692684bcc46e04b31a5c3bf217a67ddf3585efa8eabb361b5"},
            {plugins+"BotState/BotState.dll","7717e2f42e1c65bbec61e4a0fe891e70aeae9f886f7540d019a31ff03a99a199"},
            {plugins+"NadeSystem/NadeSystem.dll","2a5a68a31221818977582b45701ebb46b077eceab9f7630104f5155c46f69866"}
        };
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
                for (int i = 0; i < components.GetLength(0); i++)
                {
                    string path = Path.Combine(root, components[i,0]);
                    if (!File.Exists(path)) { b.Problem = "未找到 " + Path.GetFileName(path) + "。"; return b; }
                    if (Hash(path) != components[i,1]) { b.Problem = Path.GetFileName(path) + " 与 v1.4.10 版本不同。"; return b; }
                }
                string css = Path.Combine(root,@"addons\counterstrikesharp");
                string api = Path.Combine(css,@"api\CounterStrikeSharp.API.dll");
                if(!File.Exists(api) || Hash(api)!="a4e1982d2e130cfdd81c1a9562c016d65b2ce87c71611a7ee3bbd578d1af038e")
                { b.Problem="CounterStrikeSharp API 与私房插件的编译版本不一致。"; return b; }
                string runtimes=Path.Combine(css,@"dotnet\shared\Microsoft.NETCore.App");
                if(!Directory.Exists(runtimes) || Directory.GetDirectories(runtimes,"10.*").Length==0 ||
                    !Directory.Exists(Path.Combine(css,"plugins")))
                { b.Problem="缺少 CounterStrikeSharp 的 .NET 10 运行时或 plugins 目录。";return b; }
                string vpk = Path.Combine(root, @"overrides\botprofile.vpk");
                if (!File.Exists(vpk)) { b.Problem = "缺少 botprofile.vpk。"; return b; }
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
        readonly Desktop os;
        readonly Stopwatch waiting = new Stopwatch();
        public string Root { get; private set; }
        public bool Active { get { return !String.IsNullOrEmpty(Root); } }
        public bool SeenGame { get; private set; }
        public BotRun(Desktop system) { os = system; }
        public void Start(string path, string steam, int arena=0)
        {
            if (Active || os.GameOpen()) throw new InvalidOperationException("请先退出 CS2，再启动增强模式。");
            if (String.IsNullOrEmpty(steam)) throw new InvalidOperationException("请先安装并登录 Steam。");
            if (arena<0 || arena>=BotPlan.Codes.Length) throw new ArgumentException("地图无效。");
            if (Stage.Present(path)) throw new InvalidOperationException("请先处理之前的临时插件。");
            byte[] raw=new byte[32];
            using(var random=RandomNumberGenerator.Create())random.GetBytes(raw);
            string session=BitConverter.ToString(raw).Replace("-","").ToLowerInvariant();
            var dll=Plugin();
            BotSession.Enable(path);
            Root = path; SeenGame = false;
            try
            {
                if (os.GameOpen()) throw new InvalidOperationException("CS2 已启动，退出后请先恢复配置。");
                Stage.Install(path,dll,session);
                if (os.GameOpen()) throw new InvalidOperationException("CS2 已启动，退出后请先恢复配置。");
                Key=session;
                os.PrivateLaunch(steam,BotPlan.Codes[arena]);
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
            Key=null;
            waiting.Reset(); Root = null; SeenGame = false;
        }
        public bool Update()
        {
            if (!Active) return false;
            if (os.GameOpen()) { SeenGame = true; return false; }
            if (!SeenGame && waiting.Elapsed < TimeSpan.FromMinutes(3)) return false;
            Stop(Root);
            return true;
        }
    }
}
