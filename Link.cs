using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Globalization;
using System.Security.Principal;
using System.Threading;

namespace Hideout
{
    internal sealed class RoomState
    {
        public int Ack, Arena, People, Bots;
        public int CTBots=-1, TBots=-1;
        // Plan.Side is the starting side. Invitations and player instructions follow the live side.
        int currentSide=-1;
        public bool HasLiveSide { get { return currentSide>=0; } }
        public int Side { get { return currentSide>=0 ? currentSide : Plan==null ? -1 : Plan.Side; } }
        public string Reply, Relay, Description;
        public BotPlan Plan;
        public static RoomState Parse(string frame)
        {
            if (String.IsNullOrEmpty(frame) || frame.Length > 1024) return null;
            var fields=frame.Split('|');
            var s=new RoomState();
            if ((fields.Length!=9 && fields.Length!=11 && fields.Length!=12) || !Int32.TryParse(fields[0],out s.Ack) || s.Ack<0 ||
                !Int32.TryParse(fields[2],out s.Arena) || s.Arena < -1 || s.Arena > 4 ||
                !Int32.TryParse(fields[3],out s.People) || s.People<0 || s.People>64 ||
                !Int32.TryParse(fields[4],out s.Bots) || s.Bots<0 || s.Bots>64 ||
                (fields[7]!="1" && fields[7]!="0") || fields[1].Length>80 || fields[8].Length>120) return null;
            if (fields.Length>=11 && (!Int32.TryParse(fields[9],out s.CTBots) || s.CTBots<0 || s.CTBots>s.Bots ||
                !Int32.TryParse(fields[10],out s.TBots) || s.TBots<0 || s.TBots>s.Bots-s.CTBots)) return null;
            if (fields.Length==12)
            {
                if (fields[11]!="0" && fields[11]!="1") return null;
                s.currentSide=fields[11][0]-'0';
            }
            s.Reply=fields[1]; s.Relay=Party.IsRelay(fields[5]) ? fields[5] : "";
            s.Description=fields[8];
            if (fields[6].Length>0)
            {
                try { s.Plan=BotPlan.Decode(fields[6],fields[7]=="1"); }
                catch(FormatException) { return null; }
            }
            return s;
        }
        public static RoomState Fetch(string key,string request)
        {
            if (key==null || key.Length!=64) return null;
            try
            {
                using(var pipe=new NamedPipeClientStream(".","Hideout4."+key.Substring(0,24),PipeDirection.InOut,
                    PipeOptions.Asynchronous,TokenImpersonationLevel.Identification))
                {
                    pipe.Connect(240);
                    byte[] data=Encoding.ASCII.GetBytes(key+"|"+request+"\n");
                    pipe.Write(data,0,data.Length);
                    byte[] reply=new byte[2048]; int count=0;
                    using (var timeout=new CancellationTokenSource(1000))
                    {
                        while(count<reply.Length)
                        {
                            int n=pipe.ReadAsync(reply,count,reply.Length-count,timeout.Token).GetAwaiter().GetResult();
                            if(n==0)return null;
                            count+=n;
                            if(reply[count-1]==10) return Parse(Encoding.UTF8.GetString(reply,0,count-1));
                        }
                    }
                }
            }
            catch (Exception) { }
            return null;
        }
    }
    internal sealed class SavedPlans
    {
        readonly string home;
        public SavedPlans(string directory) {home=directory;}
        string Slot(int i)
        {
            if (i<0 || i>4) throw new ArgumentOutOfRangeException();
            return Path.Combine(home,"plan"+i.ToString(CultureInfo.InvariantCulture)+".txt");
        }
        public BotPlan Read(int i)
        {
            string file=Slot(i);
            if (!File.Exists(file))return null;
            var f=new FileInfo(file);
            if(f.Length>128 || (f.Attributes&FileAttributes.ReparsePoint)!=0)throw new FormatException("预设异常。");
            string line=File.ReadAllText(file,Encoding.ASCII);
            if(line.Length!=9 || (line[0]!='0'&&line[0]!='1') || (line[8]!='0'&&line[8]!='1'))throw new FormatException("预设已损坏。");
            var p=BotPlan.Decode(line.Substring(1,7),line[8]=='1');p.Enhanced=line[0]=='1';
            p.Code();return p;
        }
        public void Write(int i,BotPlan p)
        {
            string path=Slot(i);
            Directory.CreateDirectory(home);
            string stage=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(stage,(p.Enhanced?"1":"0")+p.Code()+(p.Rotate?"1":"0"),Encoding.ASCII);
                if (File.Exists(path)) File.Replace(stage,path,null);
                else File.Move(stage,path);
            }
            finally { if(File.Exists(stage))File.Delete(stage); }
        }
    }
}
