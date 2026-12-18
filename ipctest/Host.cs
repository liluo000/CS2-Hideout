using System.Text;
using HideoutRoom;

// Isolated Channel test. No CS2, CSS callbacks or game commands run here.
static class Host
{
    static int passed;
    static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception(message);
        passed++;
    }
    static ulong Steam(ulong universe,ulong accountType,ulong instance,uint account)
        => (universe<<56) | (accountType<<52) | (instance<<32) | account;

    static int Main()
    {
        Console.InputEncoding=new UTF8Encoding(false);
        Console.OutputEncoding=new UTF8Encoding(false);
        string relay=ServerIdentity.Format(Steam(1,4,54321,123456789));
        Check(relay=="[A:1:123456789:54321]", "synthetic game server");
        Check(ServerIdentity.Format(0)=="","null");
        Check(ServerIdentity.Format(Steam(1,4,0,0))=="","zero account");
        Check(ServerIdentity.Format(Steam(2,4,1,21))=="","wrong universe");
        Check(ServerIdentity.Format(Steam(1,1,1,21))=="","ordinary player");
        Check(ServerIdentity.Format(Steam(1,3,1,21))=="","different server type");
        Check(ServerIdentity.Format(Steam(1,4,1048575,uint.MaxValue))=="[A:1:4294967295:1048575]","max fields");
        Check(ServerIdentity.Format(Steam(1,4,0,1))=="[A:1:1:0]","zero instance");
        foreach(string bad in new[]{"", "123", new string('0',63), new string('0',65), new string('Z',64)})
        {
            bool refused=false;
            try { using var badSession=new Channel(bad); }
            catch(ArgumentException) { refused=true; }
            Check(refused,"invalid key accepted");
        }
        string key=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        var seeded=HideoutShared.RoomActions.Seed(key,"1004202",true);
        Check(Plan.Decode(HideoutShared.RoomActions.InitialCode(seeded))?.Code=="1004202" && seeded.EndsWith("1"),"start independently of desktop heartbeat");
        Check(Plan.Decode(HideoutShared.RoomActions.InitialCode(new string('0',64)))==null,"legacy key cannot autostart");
        Check(Plan.Decode(HideoutShared.RoomActions.InitialCode(HideoutShared.RoomActions.Seed(key,"5204202",false)))==null,"invalid boot mode denied");
        using var server=new Channel(key);
        string state=$"0|等待队长|0|2|0|{relay}||0|测试房间";
        server.Publish(state);
        Console.WriteLine($"READY {key} {passed}");
        // Stdin controls a mock game clock that never loads a real game.
        while(Console.ReadLine() is string line)
        {
            if (line=="end") return 0;
            if (line=="refresh")
            {
                server.Publish(state);
                Console.WriteLine("OK");
            }
            else if (line=="take")
            {
                var request=server.Take();
                if (request==null) { Console.WriteLine("EMPTY"); continue; }
                int rotate=request.Rotate?1:0;
                var p=request.Plan;
                state=$"{request.Id}|已应用调整|{p.Arena}|2|{p.Count}|{relay}|{p.Code}|{rotate}|第 3 波 · 好友配合";
                server.Publish(state);
                Console.WriteLine($"{request.Id}|{request.Action}|{p.Code}|{rotate}");
            }
            else throw new InvalidOperationException("Unknown mock clock command");
        }
        return 0;
    }
}
