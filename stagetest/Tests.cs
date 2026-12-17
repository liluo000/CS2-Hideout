// All writes are restricted to a fresh fixture under this test binary.
using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using Hideout;

internal static class StageTests
{
    static readonly string Key = new string('a',32)+new string('B',32);
    static readonly byte[] Dll = Encoding.ASCII.GetBytes("fixture-assembly-for-v4");
    static string root, parent, target, library, token;
    static int count;
    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception(name);
        ++count;
    }
    static void Block(Action action,string test)
    {
        try { action(); }
        catch (IOException) { ++count; return; }
        catch (UnauthorizedAccessException) { ++count; return; }
        catch (InvalidOperationException) { ++count; return; }
        throw new Exception("Allowed "+test);
    }
    static void Install() { Stage.Install(root,Dll,Key); }
    static void Remove() { Stage.Remove(root,Dll); }
    static string Receipt() { return Directory.GetDirectories(root,".hideout-v4-*").Single(); }
    static void Ready()
    {
        Check(Stage.Present(root),"detect installation");
        Check(Directory.GetFileSystemEntries(target).Length==2,"no additional files");
        Check(File.ReadAllBytes(library).SequenceEqual(Dll),"assembly bytes");
        Check(File.ReadAllBytes(token).SequenceEqual(Encoding.ASCII.GetBytes(Key)),"ASCII no BOM");
        Check(Directory.GetFileSystemEntries(Receipt()).Length==0 && !Receipt().Contains(Key),"recovery receipt");
    }
    static void Clear()
    {
        Check(!Stage.Present(root) && !Directory.Exists(target) && !Directory.GetDirectories(root,".hideout-v4-*").Any(),"clean state");
    }
    static void Test()
    {
        target=Stage.Location(root);
        parent=Path.GetDirectoryName(target);
        library=Path.Combine(target,"HideoutRoom.dll");
        token=Path.Combine(target,".session");
        Check(!Stage.Present("") && !Stage.Present(null),"empty root");
        Block(()=>Stage.Location("relative"),"relative path");
        Block(()=>Stage.Location(@"\\server\folder"),"UNC path");
        Block(Install,"no plugins parent");
        Check(!Directory.Exists(parent),"no manufactured plugin path");
        Directory.CreateDirectory(parent);
        Check(target==Path.Combine(root,@"addons\counterstrikesharp\plugins\HideoutRoom"),"target path");
        foreach (var bad in new string[]{null,""," ",Key+"\n",Key+"A",new string('1',63),new string('\u732B',64),new string('z',64)})
            Block(()=>Stage.Install(root,Dll,bad),"malformed key");
        Block(()=>Stage.Install(root,null,Key),"null assembly");
        Block(()=>Stage.Install(root,new byte[0],Key),"empty assembly");
        Clear();
        Remove();
        string sentinel=Path.Combine(parent,"existing.txt");
        File.WriteAllText(sentinel,"keep me");
        Directory.CreateDirectory(target);
        Block(Install,"preexisting empty folder");
        Block(Remove,"preexisting folder removal");
        File.WriteAllBytes(library,Dll); File.WriteAllText(token,Key);
        Block(Remove,"unmanaged same-content fixture");
        Check(File.Exists(token)&&File.Exists(library),"matching unmanaged files kept");
        File.Delete(token); File.Delete(library); Directory.Delete(target);
        Install(); Ready();
        Block(Install,"duplicate install");
        Block(()=>Stage.Remove(root,Encoding.ASCII.GetBytes("another assembly")),"wrong version");
        Ready();
        using(var f=File.Open(token,FileMode.Open,FileAccess.Read,FileShare.None)) Block(Remove,"locked token");
        Ready();
        using(var f=File.Open(library,FileMode.Open,FileAccess.Read,FileShare.Read)) Block(Remove,"locked assembly");
        Ready();
        File.WriteAllText(token,new string('C',64));
        Block(Remove,"changed valid-format key");
        Check(File.Exists(library)&&File.ReadAllText(token)==new string('C',64),"changed token preserved");
        File.WriteAllText(token,Key);
        var changed=(byte[])Dll.Clone(); changed[0]^=0x20;
        File.WriteAllBytes(library,changed);
        Block(Remove,"assembly changed in place");
        Check(File.Exists(token)&&File.ReadAllBytes(library).SequenceEqual(changed),"changed DLL preserved");
        File.WriteAllBytes(library,Dll);
        Remove(); Clear(); Remove();
        Install(); var data=Path.Combine(target,"local.data");
        File.WriteAllText(data,"preserved");
        Block(Remove,"foreign file not deleted");
        Check(File.ReadAllText(data)=="preserved" && !File.Exists(token) && !File.Exists(library),"only owned files removed");
        File.Delete(data); Directory.Delete(target);
        Install(); File.Delete(library); Remove(); Clear();
        Install(); File.Delete(token); Remove(); Clear();
        Install(); Directory.Move(target,Path.Combine(Receipt(),"room"));
        Check(Stage.Present(root),"pending recovery detected");
        Block(Install,"abandoned installation");
        Remove(); Clear();
        Install(); File.Delete(library); File.Delete(token); Directory.Delete(target);
        Remove(); Clear();
        Install(); var receipt=Receipt();
        var moved=receipt+".hold"; Directory.Move(receipt,moved);
        Block(Remove,"missing receipt");
        Directory.Move(moved,receipt); Ready(); Remove();
        int winners=0;
        var threads=Enumerable.Range(0,4).Select(i=>new Thread(()=> {
            try { Install(); Interlocked.Increment(ref winners); }
            catch (Exception ex) { if (!(ex is IOException || ex is InvalidOperationException)) throw; }
        })).ToArray();
        foreach(var th in threads) th.Start();
        foreach(var th in threads) th.Join();
        Check(winners==1,"one installer at a time");
        Ready(); Remove(); Clear();
        Check(File.ReadAllText(sentinel)=="keep me","neighbor intact");
        File.Delete(sentinel);
        Directory.Delete(parent);
        Directory.Delete(Path.GetDirectoryName(parent));
        Directory.Delete(Path.Combine(root,"addons"));
    }
    static int Main()
    {
        var dir=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        root=Path.GetFullPath(Path.Combine(dir,"stage-"+Guid.NewGuid().ToString("N").Substring(0,12)));
        if (!root.StartsWith(dir+"stage-",StringComparison.OrdinalIgnoreCase)||Directory.Exists(root)) return 2;
        Directory.CreateDirectory(root);
        try
        {
            Test();
            Directory.Delete(root,false);
            Console.WriteLine("Stage PASS: {0} checks",count);
            return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
