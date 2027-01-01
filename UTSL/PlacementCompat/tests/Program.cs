using System.Reflection;
using System.Runtime.CompilerServices;
using UnifierTSL.Servers;
using Terraria;
using Game=Terraria.Main;
using Terraria.ObjectData;
class WorldCheck
{
    static void Main(string[] args)
    {
        if(args.Length!=1)throw new ArgumentException("需要提供隔离 UTSL 运行目录");
        args[0]=Path.GetFullPath(args[0]);
        AppDomain.CurrentDomain.AssemblyResolve+=(_,ev)=>{
            string name=new AssemblyName(ev.Name).Name+".dll";
            foreach(string dir in new[]{"lib","plugins","plugins/TShockAPI","plugins/TShockAPI/lib","plugins/CustomPlayer/lib","app"}){
                var file=Path.Combine(args[0],dir,name);if(File.Exists(file))return Assembly.LoadFrom(file);
            }
            return null;
        };
        var temp=Directory.CreateTempSubdirectory("placement-test-");
        var work=Environment.CurrentDirectory;
        try { Environment.CurrentDirectory=temp.FullName; Run(args); }
        finally { Environment.CurrentDirectory=work; temp.Delete(true); }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(string[] args)
    {
        Terraria.Program.SavePath=Environment.CurrentDirectory;
        Game.SkipAssemblyLoad=true;
        Game.rand=new Terraria.Utilities.UnifiedRandom(42);
        UnifiedServerProcess.GlobalInitializer.Initialize(new UnifiedServerProcess.RootContext("test"));
        var events=typeof(UnifierTSL.UnifierApi).GetProperty("EventHub")!;
        events.SetValue(null,Activator.CreateInstance(events.PropertyType,true));
        var context=new System.Runtime.Loader.AssemblyLoadContext("PlacementCheck",true);
        context.Resolving+=(_,name)=>Assembly.Load(name);
        var pluginType=context.LoadFromAssemblyPath(Path.Combine(args[0],"plugins","PlacementCompat.dll")).GetType("PlacementCompat.PlacementPlugin")!;
        UnifierTSL.Plugins.BasePlugin NewPlugin()=>(UnifierTSL.Plugins.BasePlugin)Activator.CreateInstance(pluginType)!;
        var plugin=NewPlugin();
        plugin.InitializeAsync(null!,[]).GetAwaiter().GetResult();
        var a=World("A");
        var b=World("B");
        var buffer=new MessageBuffer { whoAmI=1 };
        a.Netplay.Clients[1].State=10;
        void Packet(params byte[] data)
        {
            data.CopyTo(buffer.readBuffer,0);
            buffer.ResetReader();
            buffer.GetData(a,0,data.Length,out int kind);
            Check(kind==data[0],"packet");
        }
        foreach(byte action in new byte[]{0,2,4})
        {
            byte left=(byte)(action==2?109:110);
            Packet(34,action,110,0,119,0,0,0,0,0);
            int chest=a.Chest.FindChest(left,118);
            Check(chest>=0,"packet 34");
            Packet(31,left,0,118,0);
            Check(a.Main.player[1].chest==chest,"packet 31");
            a.Main.player[1].chest=-1;
            var contents=a.Main.chest[chest].item[0]=new Item {type=42,stack=1};
            Packet(34,(byte)(action+1),left,0,118,0,0,0,0,0);
            Check(a.Chest.FindChest(left,118)==chest && contents.stack==1,"nonempty break");
            contents.stack=0;
            Packet(34,(byte)(action+1),left,0,118,0,0,0,0,0);
            Check(a.Chest.FindChest(left,118)==-1 && !a.Main.tile[left,118].active(),"packet break");
            Check(!a.WorldGen.destroyObject,"finish tile destruction");
            for(int tx=left;tx<=111;tx++) for(int ty=118;ty<120;ty++)
                Check(!a.Main.tile[tx,ty].active(),$"residual {tx},{ty} type={a.Main.tile[tx,ty].type}");
            Console.WriteLine($"PASS network 34/31/34 action={action} protected/empty");
        }
        int first=Place(a,60,21);
        Check(b.Chest.FindChest(60,118)==-1,"isolation");
        var other=Place(b,60,467);
        Check(!ReferenceEquals(a.Main.chest[first],b.Main.chest[other]),"distinct");
        Place(a,70,467);
        Place(a,80,88);
        Check(a.WorldGen.PlaceChest(90,100,21,false,0)==-1,"no floor");
        Check(a.WorldGen.PlaceChest(60,119,21,false,0)==-1,"occupied");
        Console.WriteLine("PASS no support, occupied, separate worlds");
        using var ms=new MemoryStream();
        a.WorldFile.SaveChests(new BinaryWriter(ms));
        var restored=World("Restored");
        for(int i=50;i<90;i++) for(int j=118;j<120;j++)restored.Main.tile[i,j]=a.Main.tile[i,j];
        var file=restored.WorldFile;
        file.GetType().GetField("_versionNumber",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static)!.SetValue(file,329);
        ms.Position=0;
        file.LoadChests(new BinaryReader(ms));
        foreach(int x in new[]{60,70,79})Check(restored.Chest.FindChest(x,118)>=0,"restore "+x);
        Console.WriteLine("PASS v329 SaveChests/LoadChests");
        var item=a.Main.chest[first].item[0]=new Item {type=42,stack=1};
        Check(!a.Chest.DestroyChest(60,118),"protect contents");
        item.stack=0;
        a.WorldGen.KillTile(60,118,false,false,true);
        Check(a.Chest.FindChest(60,118)<0 && !a.Main.tile[60,118].active(),"removed");
        Check(b.Chest.FindChest(60,118)==other,"other");
        Console.WriteLine("PASS remove");
        plugin.ShutdownAsync().Wait();
        plugin.DisposeAsync(true).AsTask().Wait();
        var next=NewPlugin();
        ((UnifierTSL.Plugins.IHotReloadPlugin)next).ActivateHotReloadAsync(default!).Wait();
        Place(a,100,21);
        next.ShutdownAsync().Wait();
        Console.WriteLine("PASS reload");
    }
    static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
    static int Place(ServerContext w,int x,ushort kind)
    {
        int id=w.WorldGen.PlaceChest(x,119,kind,false,0);
        Check(id>=0,"place "+kind);
        var box=w.Main.chest[id];
        Check(w.Main.tile[x,119].type==kind && w.Chest.FindChest(box.x,box.y)==id,"lookup");
        Check(w.Chest.UsingChest(id)<0,"free");
        w.Main.player[1].chest=id;
        Check(w.Chest.UsingChest(id)==1,"access");
        w.Main.player[1].chest=-1;
        Console.WriteLine($"PASS {w.Name} {kind} placed={id} at {box.x},{box.y} open/close");
        return id;
    }
    static ServerContext World(string name)
    {
        var source=IWorldDataProvider.GenerateOrLoadExisting(name,4200,1200,0,"245");
        var world=new ServerContext(name,source,null!);

        world.Main.Initialize_TileAndNPCData1();
        world.Main.Initialize_TileAndNPCData2();
        TileObjectData.Initialize(world);

        world.Main.tile=TileCollection.Create(256,256,name);
        world.NetManager??=new Terraria.Net.NetManager(world);
        world.Main.dedServ=true;
        Game.netMode=2;
        // Netplay.Initialize allocates all send buffers on a running server.
        // Item drop broadcasts must also have them in this offline fixture.
        for(int i=0;i<world.NetMessage.buffer.Length;i++)
            world.NetMessage.buffer[i]??=new MessageBuffer{whoAmI=i};
        for(int i=0;i<world.Netplay.Clients.Length;i++)
        {
            var client=world.Netplay.Clients[i]??=new RemoteClient();
            client.Socket??=new Terraria.Net.Sockets.TcpSocket();
        }
        world.Main.PylonSystem??=new Terraria.GameContent.TeleportPylonsSystem(world);
        if(world.TileEntity.manager==null)world.TileEntity.InitializeAll();
        world.Main.maxTilesX=world.Main.maxTilesY=256;
        for(int i=0;i<world.Main.item.Length;i++)world.Main.item[i]??=new();
        for(int i=0;i<world.Main.player.Length;i++)world.Main.player[i]??=new Player();
        world.Main.player[1].active=true;
        world.Main.player[1].chest=-1;
        for(int i=30;i<200;i++){
            var tile=world.Main.tile[i,120];
            tile.active(true);tile.type=1;world.Main.tile[i,120]=tile;
        }
        return world;
    }
}
