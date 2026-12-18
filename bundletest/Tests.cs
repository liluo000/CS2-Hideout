// Only ever operate on a fresh directory created beside the test executable.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Hideout;

internal static class BundleTests
{
    const string Framework="addons/metamod/bin/win64/server.dll";
    const string Runtime="addons/counterstrikesharp/dotnet/shared/Microsoft.NETCore.App/10.0.3/coreclr.dll";
    const string Plugins="addons/counterstrikesharp/plugins/";
    const string Profile="overrides/botprofile.vpk", Config="addons/BotVision/config.json", Vdf="addons/metamod.vdf";
    const string Receipt=".hideout-core-v41";
    static readonly string[] Names={"BotAI","BotAimImprover","BotBuy","BotControllerImpl","BotHiderImpl","BotRandomizer","BotState","NadeSystem","RoundDamageRecap"};
    static string root;
    static int count;
    static byte[] core;
    static string Plugin(string name) { return Plugins+name+"/"+name+".dll"; }
    static string P(string path) { return Path.Combine(root,path); }
    static string Cache() { return Directory.GetDirectories(root,".hideout-cache-*").Single(); }
    static string Read(string name) { return File.ReadAllText(P(name)); }
    static void Write(string name,string data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(P(name)));
        File.WriteAllText(P(name),data);
    }
    static void Clear(string name)
    {
        string path=P(name);
        if (File.Exists(path)) File.Delete(path);
        for (var dir=Directory.GetParent(path);dir!=null && !dir.FullName.Equals(root,StringComparison.OrdinalIgnoreCase);dir=dir.Parent)
        {
            if (!dir.Exists || dir.EnumerateFileSystemInfos().Any()) break;
            dir.Delete(false);
        }
    }
    static void Check(bool test,string message)
    {
        if (!test) throw new Exception(message);
        count++;
    }
    static void Clean()
    {
        Check(!Bundle.Present(root),"no receipt");
        Check(!Directory.EnumerateFileSystemEntries(root).Any(),"unexpected leftovers");
    }
    static void Block(Action action,string name)
    {
        try { action(); }
        catch (IOException) { count++; return; }
        catch (InvalidDataException) { count++; return; }
        catch (InvalidOperationException) { count++; return; }
        catch (UnauthorizedAccessException) { count++; return; }
        throw new Exception("allowed "+name);
    }
    static void Add(ZipArchive archive,string path,string body,bool link=false)
    {
        var entry=archive.CreateEntry(path);
        if (link) entry.ExternalAttributes=unchecked((int)0xA1FF0000);
        using(var writer=new StreamWriter(entry.Open())) writer.Write(body);
    }
    static byte[] Build(string extra=null,bool link=false,bool omitDefault=false)
    {
        using(var buf=new MemoryStream())
        {
            using(var archive=new ZipArchive(buf,ZipArchiveMode.Create,true))
            {
                Add(archive,Framework,"framework");
                Add(archive,Runtime,"runtime");
                Add(archive,Config,"default-config");
                Add(archive,Vdf,"default-vdf");
                foreach(var name in Names) Add(archive,Plugin(name),"new-"+name);
                foreach(var profile in new[]{"Low","Medium","High"}) Add(archive,"overrides/"+profile+"/botprofile.vpk",profile);
                if (!omitDefault) Add(archive,Profile,"default");
                if (extra!=null) Add(archive,extra,"extra",link);
            }
            return buf.ToArray();
        }
    }
    static void Install(int profile=-1,byte[] zip=null)
    {
        using(var stream=new MemoryStream(zip??core,false)) Bundle.Install(root,profile,stream);
    }
    static void Remove() { Bundle.Remove(root); }

    static void Validations()
    {
        Clean();
        Check(!Bundle.Present(null) && !Bundle.Present(""),"null/missing root");
        foreach(var invalid in new[]{"relative",@"\\server\share","C:\\","."})
            Block(()=>Bundle.Install(invalid,0,new MemoryStream(core)),"invalid root");
        Block(()=>Install(-2),"negative profile");
        Block(()=>Install(3),"excess profile");
        Block(()=>Install(0,new byte[]{1,2,3}),"bad zip");
        foreach(var name in new[]{"/addons/a","addons/../escaped.dll","../escaped.dll","addons/./game",
            "addons//x","addons/file.txt:ads","addons/foo./x","addons/NUL.txt","addons/a ","addons/COM1",
            "addons\\..\\gameinfo.gi","gameinfo.gi","overrides/X/botprofile.vpk","overrides/High/botprofile.dll",
            "addons/METAMOD.VDF", "addons/metamod","addons/metamod.vdf/child"})
            Block(()=>Install(1,Build(name)),name);
        Block(()=>Install(-1,Build("addons/linked.dll",true)),"archive symlink");
        Clean();
        Write(Receipt,"foreign");
        Check(Bundle.Present(root),"unknown receipt detected");
        Block(()=>Install(),"receipt conflict");
        Block(Remove,"bad receipt");
        Check(Read(Receipt)=="foreign","receipt preserved");
        Clear(Receipt);
        Write("addons","wrong-kind");
        Block(()=>Install(),"wrong file type");
        Check(Read("addons")=="wrong-kind","wrong kind preserved");
        Clear("addons");
        Clean();
        foreach(var path in new[]{Framework,Runtime,Plugins+"Third/Third.dll","addons/native.dll","addons/tool.exe"})
        {
            Write(path,"other-build");
            Block(()=>Install(-1,path==Framework||path==Runtime?core:Build(path)),"conflict "+path);
            Check(Read(path)=="other-build" && !Bundle.Present(root),"no clobber on conflict");
            Clear(path);
            Clean();
        }
        var alternate=Runtime.Replace("10.0.3","10.0.4");
        Write(alternate,"newer");
        Block(()=>Install(),"newer runtime would win resolution");
        Check(Read(alternate)=="newer" && !Bundle.Present(root),"runtime mismatch preserved");
        Clear(alternate);
        Clean();
    }
    static void FreshAndExisting()
    {
        Remove();
        for (int profile=-1;profile<=2;profile++)
        {
            Install(profile);
            Check(Bundle.Present(root),"receipt");
            Check(Read(Profile)==new[]{"default","Low","Medium","High"}[profile+1],"selected profile");
            Check(!Directory.Exists(P("overrides/Low")),"skip other profiles");
            Check(Read(Framework)=="framework" && Read(Runtime)=="runtime","runtime");
            Check(Read(Config)=="default-config" && Read(Vdf)=="default-vdf","defaults");
            foreach(var name in Names) Check(Read(Plugin(name))=="new-"+name,"plugin supplied");
            Block(()=>Install(),"duplicate");
            Remove(); Remove(); Clean();
        }
        Install(-1,Build(null,false,true));
        Check(Read(Profile)=="Medium","fallback medium");
        Remove(); Clean();
        Write(Framework,"framework"); Write(Runtime,"runtime");
        Write(Profile,"custom"); Write(Config,"cfg"); Write(Vdf,"vdf");
        foreach(var name in Names) Write(Plugin(name),"old-"+name);
        var stamp=new DateTime(2018,3,5,5,7,0,DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(P(Framework),stamp);
        using(var locked=File.Open(P(Framework),FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Install();
            Check(Read(Profile)=="custom","default keeps profile");
            Check(Read(Config)=="cfg" && Read(Vdf)=="vdf","existing settings");
            Check(Directory.GetFiles(Cache(),"*.old").Length==Names.Length,"only plugin replacements");
            foreach(var name in Names) Check(Read(Plugin(name))=="new-"+name,"temporary "+name);
            Remove();
        }
        Check(File.GetLastWriteTimeUtc(P(Framework))==stamp,"matching library untouched");
        foreach(var name in Names) Check(Read(Plugin(name))=="old-"+name,"restore "+name);
        Install(2);
        Check(Read(Profile)=="High","explicit profile");
        Write(Config,"edited");
        Write(Profile,"changed-profile");
        Write(Plugin("BotAI"),"changed-dll");
        Remove();
        Check(Read(Config)=="edited" && Read(Profile)=="custom","keep edits and restore profile");
        Check(Read(Plugin("BotAI"))=="old-BotAI","restore edited DLL");
        var keep=Directory.GetDirectories(root,".hideout-preserved-*").Single();
        var files=Directory.GetFiles(keep);
        Check(files.Length==2 && files.Any(x=>File.ReadAllText(x)=="changed-profile") &&
            files.Any(x=>File.ReadAllText(x)=="changed-dll"),"preserved overrides");
        foreach(var path in files) File.Delete(path);
        Directory.Delete(keep);
        foreach(var name in Names) Clear(Plugin(name));
        foreach(var path in new[]{Framework,Runtime,Profile,Config,Vdf}) Clear(path);
        Clean();
        Write(Plugin("BotAI"),"new-BotAI");
        using(var locked=File.Open(P(Plugin("BotAI")),FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Install();
            Check(Directory.GetFiles(Cache(),"*.old").Length==0,"matching plugin never replaced");
            Remove();
        }
        Check(Read(Plugin("BotAI"))=="new-BotAI","matching plugin still present");
        Clear(Plugin("BotAI"));
        Clean();
    }
    sealed class FailExtract : MemoryStream
    {
        public FailExtract(byte[] bytes):base(bytes,false) {}
        public override int Read(byte[] buffer,int offset,int count)
        {
            if (File.Exists(P(Receipt))) throw new IOException("interrupted extraction");
            return base.Read(buffer,offset,count);
        }
    }
    static void Recovery()
    {
        using(var stream=new FailExtract(core))
            Block(()=>Bundle.Install(root,-1,stream),"interrupted extraction");
        Clean();
        Write(Plugin("BotAI"),"old");
        using(var locked=File.Open(P(Plugin("BotAI")),FileMode.Open,FileAccess.Read,FileShare.Read))
            Block(()=>Install(),"locked destination");
        Check(Read(Plugin("BotAI"))=="old" && !Bundle.Present(root),"install rollback");
        Install();
        var receipt=File.ReadAllBytes(P(Receipt));
        var altered=(byte[])receipt.Clone(); altered[altered.Length-5]^=1;
        File.WriteAllBytes(P(Receipt),altered);
        Block(Remove,"tampered plan");
        Check(Read(Plugin("BotAI"))=="new-BotAI","refuse altered plan");
        File.WriteAllBytes(P(Receipt),receipt);
        var backup=Directory.GetFiles(Cache(),"*.old").Single();
        File.WriteAllText(backup,"damaged");
        Block(Remove,"tampered backup");
        Check(Read(Plugin("BotAI"))=="new-BotAI" && Bundle.Present(root),"retain backup for inspection");
        Check(Read(Profile)=="default" && Read(Plugin("BotState"))=="new-BotState","backup preflight before removal");
        File.WriteAllText(backup,"old");
        File.Move(backup,backup+".hold");
        Block(Remove,"missing backup");
        Check(Read(Plugin("BotAI"))=="new-BotAI","missing backup no clobber");
        File.Move(backup+".hold",backup);
        // Replay a crash between moving the original away and publishing the new file.
        File.Move(P(Plugin("BotAI")),Path.ChangeExtension(backup,"new"));
        Remove();
        Check(Read(Plugin("BotAI"))=="old","restore after interrupted swap");
        Install();
        backup=Directory.GetFiles(Cache(),"*.old").Single();
        File.Move(P(Plugin("BotAI")),Path.ChangeExtension(backup,"new"));
        File.Move(backup,P(Plugin("BotAI")));
        Remove();
        Check(Read(Plugin("BotAI"))=="old","restore before swap");
        Clear(Plugin("BotAI")); Clean();
        Install();
        File.Delete(P(Framework));
        Write(Config,"changed");
        Write("addons/custom.ini","mine");
        var temp=P("addons/replaced.dll");
        File.Move(P(Runtime),temp); Write(Runtime,"runtime");
        using(var locked=File.Open(P(Profile),FileMode.Open,FileAccess.Read,FileShare.Read))
            Block(Remove,"locked published file");
        Check(Bundle.Present(root),"retryable locked recovery");
        Remove();
        Check(Read(Config)=="changed" && Read("addons/custom.ini")=="mine","modified and external files");
        Check(Read(Runtime)=="runtime","same content different file retained");
        Clear(Config); Clear("addons/custom.ini"); Clear(Runtime); Clear("addons/replaced.dll"); Clean();
        Install();
        var outsider=Path.Combine(Cache(),"external.data");
        File.WriteAllText(outsider,"mine");
        Block(Remove,"unexpected cache contents");
        Check(File.ReadAllText(outsider)=="mine","foreign cache file retained");
        File.Delete(outsider); Remove(); Clean();
        int winners=0;
        var threads=Enumerable.Range(0,3).Select(i=>new Thread(()=> {
            try { Install(); Interlocked.Increment(ref winners); }
            catch (IOException) { }
        })).ToArray();
        foreach(var t in threads) t.Start();
        foreach(var t in threads) t.Join();
        Check(winners==1,"single writer"); Remove(); Clean();
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    [return: MarshalAs(UnmanagedType.I1)]
    static extern bool CreateSymbolicLink(string path,string target,int flags);
    static bool Link(string other)
    {
        if (CreateSymbolicLink(P("addons"),other,3) || CreateSymbolicLink(P("addons"),other,1)) return true;
        // Standard users can make a directory junction even without Developer Mode.
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe"),"/d /c mklink /J addons other") {
            WorkingDirectory=root, UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true
        };
        using(var proc=Process.Start(info)) { proc.WaitForExit(); return proc.ExitCode==0; }
    }
    static void Links()
    {
        var other=P("other"); Directory.CreateDirectory(other);
        if (Link(other))
        {
            Block(()=>Install(),"linked parent");
            Check(!Directory.EnumerateFileSystemEntries(other).Any(),"no traversal");
            Directory.Delete(P("addons"),false);
            Install();
            Directory.Move(P("addons"),P("parked"));
            Check(Link(other),"replacement link");
            Block(Remove,"replaced parent");
            Directory.Delete(P("addons"),false);
            Directory.Move(P("parked"),P("addons")); Remove();
        }
        else Console.WriteLine("Symlink privilege unavailable. Link tests skipped.");
        Directory.Delete(other,false); Clean();
    }
    static void DeepPaths()
    {
        string home=root;
        string nested=Path.Combine(home,new string('q',Math.Max(8,129-home.Length)));
        Directory.CreateDirectory(GamePath.ForIO(nested));
        root=nested;
        try
        {
            string deep="addons/"+new string('d',122)+"/library.dll";
            var package=Build(deep);
            string file=GamePath.Child(root,deep);
            Check(P(deep).Length>=260,"test fixture exercises a path beyond MAX_PATH");
            Install(-1,package);
            Check(File.ReadAllText(file)=="extra","long component extracted");
            using(var held=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                Block(Remove,"locked long component");
            Check(Bundle.Present(root),"locked long path can be retried");
            Remove(); Clean();
            // An existing different DLL in the deep directory must not be overwritten.
            string folder=Path.GetDirectoryName(file);
            Directory.CreateDirectory(folder);
            File.WriteAllText(file,"original");
            Block(()=>Install(-1,package),"long component conflict");
            Check(!Bundle.Present(root) && File.ReadAllText(file)=="original","deep conflict untouched");
            File.Delete(file); Directory.Delete(folder,false);
            Directory.Delete(GamePath.Child(root,"addons"),false);
            Clean();
        }
        finally { root=home; }
        Directory.Delete(GamePath.ForIO(nested),false);
    }
    static void Full(Stream source)
    {
        var clock=Stopwatch.StartNew();
        Bundle.Install(root,0,source);
        long install=clock.ElapsedMilliseconds;
        Check(File.Exists(P(Framework)) && File.Exists(P(Runtime)) && File.Exists(P(Profile)),"full package");
        clock.Restart();
        Remove();
        Console.WriteLine("Full install {0} ms, restore {1} ms",install,clock.ElapsedMilliseconds);
        Clean();
    }
    public static int Main(string[] args)
    {
        var home=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        root=Path.GetFullPath(Path.Combine(home,"b-"+Guid.NewGuid().ToString("N").Substring(0,12)));
        if (!root.StartsWith(home+"b-",StringComparison.OrdinalIgnoreCase) || Directory.Exists(root)) return 2;
        Directory.CreateDirectory(root);
        try
        {
            core=Build(); Validations(); FreshAndExisting(); Recovery(); Links(); DeepPaths();
            using(var src=typeof(BundleTests).Assembly.GetManifestResourceStream("Core.zip"))
            {
                if (src!=null) Full(src);
                else if (args.Contains("--stdin")) using(var input=Console.OpenStandardInput()) Full(input);
            }
            Directory.Delete(root,false);
            Console.WriteLine("Bundle PASS: {0} checks",count);
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
