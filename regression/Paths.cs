using System;
using System.IO;
using System.Linq;
namespace Hideout
{
    internal sealed class Desktop
    {
        internal bool Running,Fail;
        internal int Launches;
        public bool GameOpen() {return Running;}
        public void PrivateLaunch(string file,string map,bool ranked)
        {
            ++Launches;
            if(Fail)throw new IOException("simulated launch failure");
        }
    }
    internal sealed class Probe
    {
        const string Data="GameInfo {\n FileSystem {\n SearchPaths {\n Game csgo\n Game core\n }\n }\n}\n";
        static string Setup(int length)
        {
            string parent=Path.GetTempPath();
            string path=Path.Combine(parent,Guid.NewGuid().ToString("N").Substring(0,12).PadRight(Math.Max(12,length-parent.Length),'_'));
            if(Directory.Exists(path))throw new IOException("Path already exists");
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path,"gameinfo.gi"),Data);
            return path;
        }
        static bool Clean(string path)
        {
            return BotSession.Inspect(path)==BotState.Normal && !Stage.Present(path) && !Bundle.Present(path)
                && File.ReadAllText(Path.Combine(path,"gameinfo.gi"))==Data
                && Directory.GetFiles(path,"*",SearchOption.AllDirectories).Length==1;
        }
        static void Tidy(string path)
        {
            if(!Clean(path)) throw new Exception("Unexpected leftovers");
            File.Delete(Path.Combine(path,"gameinfo.gi"));
            Directory.Delete(path);
        }
        static int Main()
        {
            var os=new Desktop();
            var run=new BotRun(os);
            foreach(int length in new[]{124,125,130,159,240})
            {
                string path=Setup(length);
                int n=os.Launches;
                string msg="OK";
                try {run.Start(path,"sim");run.Stop(path);}
                catch(Exception ex){msg=ex.GetType().Name;}
                Console.WriteLine("Root={0} longest={1} result={2} launches={3} clean={4}",path.Length,path.Length+135,msg,os.Launches-n,Clean(path));
                Tidy(path);
                if(msg!="OK" || os.Launches-n!=1) return 1;
            }
            var root=Setup(Math.Max(78,Path.GetTempPath().Length+18));
            os.Fail=true;
            try {run.Start(root,"sim");return 1;}
            catch(IOException ex){Console.WriteLine("Failure={0} clean={1} active={2}",ex.Message,Clean(root),run.Active);}
            if(!Clean(root) || run.Active) return 1;
            os.Fail=false;
            run.Start(root,"sim");
            try{run.Start(root,"sim");return 1;}
            catch(InvalidOperationException){Console.WriteLine("Duplicate start blocked. active={0} managed={1}",run.Active,BotSession.Inspect(root));}
            Console.WriteLine("Launch pending, should restore={0}",run.ShouldRestore());
            if(!run.Active || run.ShouldRestore())return 1;
            os.Running=true;
            if(run.Update())return 1;
            os.Running=false;
            using(var file=File.Open(Path.Combine(Stage.Location(root),"HideoutRoom.dll"),FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                try{run.Update();return 1;}
                catch(IOException){Console.WriteLine("Locked DLL: stop blocked, state={0} active={1} stage={2}",BotSession.Inspect(root),run.Active,Stage.Present(root));}
            }
            if(!run.Active || !Stage.Present(root))return 1;
            run.Stop(root);
            Console.WriteLine("After retry clean={0}",Clean(root));
            Tidy(root);
            Console.WriteLine("PASS path lengths, launch rollback, duplicate prevention, locked-file retry");
            return 0;
        }
    }
}
