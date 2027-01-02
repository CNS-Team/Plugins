using System.Collections.Immutable;
using TrProtocol.NetPackets;
using TShockAPI.Configuration;
using TShockAPI.Hooks;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Network;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnifierTSL.Servers;
using Terraria;
using Game = Terraria.Main;
using Terraria.ObjectData;
using WorldSwitchRouter;
using AntiCheatingTool;
using TerrariaApi.Server;
using TShockAPI;
using TrProtocol;

internal static class MapCheck
{
    static void Main(string[] args)
    {
        if(args.Length!=2 && !(args.Length==3 && args[2]=="--sections-only")) throw new ArgumentException("Supply an isolated runtime and one v329 world copy");
        args[0]=Path.GetFullPath(args[0]);
        args[1]=Path.GetFullPath(args[1]);
        AppDomain.CurrentDomain.AssemblyResolve+=(_,ev)=>{
            string name=new AssemblyName(ev.Name).Name+".dll";
            foreach(string dir in new[]{"lib","plugins","plugins/TShockAPI","plugins/TShockAPI/lib","plugins/CustomPlayer/lib","app"}){
                var file=Path.Combine(args[0],dir,name);if(File.Exists(file))return Assembly.LoadFrom(file);
            }
            return null;
        };
        var temp=Directory.CreateTempSubdirectory("map-check-");
        var work=Environment.CurrentDirectory;
        try { Environment.CurrentDirectory=temp.FullName; Run(args); }
        finally { Environment.CurrentDirectory=work; temp.Delete(true); }
    }

    private sealed class Offline : TSPlayer
    {
        public required ServerContext World { get; init; }
        public Offline() : base("offline-check") { Index=1; IsLoggedIn=true; }
        public override ServerContext GetCurrentServer() => World;
        public override void SendData(MessageID type, string text, int number, float number2, float number3, float number4, int number5)
            => throw new InvalidOperationException("unexpected forced close");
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
        using var stream=typeof(Game).Assembly.GetManifestResourceStream("Terraria.Libraries.DotNetZip.Ionic.Zip.CF.dll")!;
        var zip=System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromStream(stream);
        AppDomain.CurrentDomain.AssemblyResolve+=(_,e)=>new AssemblyName(e.Name).Name==zip.GetName().Name ? zip : null;

        var w=World("Offline");
        w.Netplay.Clients[1].State=10;
        using var r=new BinaryReader(File.OpenRead(args[1]));
        var file=w.WorldFile;
        Check(r.ReadInt32()==329,"expected version 329");
        r.BaseStream.Position=0;
        Check(file.LoadFileFormatHeader(r,out var important,out var offsets),"header");
        r.BaseStream.Position=offsets[0];r.ReadString();r.ReadString();r.ReadBytes(8+16+4+16);
        int height=r.ReadInt32(),width=r.ReadInt32();
        Check(width>3000&&width<=8400&&height>1000&&height<=2400,"dimensions");
        // Game mode, nine seed flags, two timestamps, moon, tree and background choices.
        r.ReadBytes(4+9+16+1+17*4);
        int sx=r.ReadInt32(),sy=r.ReadInt32();
        Check(sx>0&&sx<width&&sy>0&&sy<height,"spawn "+sx+","+sy);
        w.Main.maxTilesX=width; w.Main.maxTilesY=height;
        w.Main.maxSectionsX=width/200;w.Main.maxSectionsY=height/150;
        w.Main.tile=TileCollection.Create(width,height,"map");
        Lang.InitializeLegacyLocalization();w.TileID.Sets.PostSetupContent();
        w.WorldGen.tileCounts=new int[w.Main.tileSolid.Length];
        r.BaseStream.Position=offsets[1];
        file.LoadWorldTiles(r,important);
        Check(r.BaseStream.Position==offsets[2],"tile section");
        file.LoadChests(r);
        Check(r.BaseStream.Position==offsets[3],"chest section");
        file.LoadSigns(r);
        Check(r.BaseStream.Position==offsets[4],"sign section");
        r.BaseStream.Position=offsets[5];file.LoadTileEntities(r);
        Check(r.BaseStream.Position==offsets[6],"entity section");
        Console.WriteLine($"{Path.GetFileName(args[1])} {width}x{height} spawn={sx},{sy} signs={w.Main.sign.Count(s=>s!=null)} entities={w.TileEntity.ByID.Count}");
        if (args.Length == 2) Chests(w);
        Sections(w,sx/200,sy/150,zip);
    }

    delegate void OpenHandler(ref ReceivePacketEvent<RequestChestOpen> e);
    delegate void StateHandler(ref ReceivePacketEvent<SyncPlayerChest> e);
    static unsafe void Chests(ServerContext w)
    {
        var buffer=new MessageBuffer{whoAmI=1};
        var worldChests=w.Main.chest.Where(c=>c!=null).ToArray();
        var guard=typeof(AntiCheatingToolPlugin).GetMethod("HandleChestProtection", BindingFlags.NonPublic|BindingFlags.Static)!
            .CreateDelegate<Action<Config,GetDataEventArgs,TSPlayer>>();
        var cfg=new Config(); cfg.MultiChestProtect.MaxOpenChests=1;
        var ts=new Offline{World=w};
        TShock.Players[1]=ts;
        var config=(TShockConfig)RuntimeHelpers.GetUninitializedObject(typeof(TShockConfig));
        var settings=new TShockSettings{RangeChecks=true,RegionProtectChests=false};
        typeof(ServerConfigFile<TShockSettings>).GetField("cachedServerSettings",BindingFlags.Instance|BindingFlags.NonPublic)!
            .SetValue(config,ImmutableDictionary<string,TShockSettings>.Empty.Add(w.Name,settings));
        TShock.Config=config;
        PlayerHooks.PlayerHasBuildPermission+=e=>e.Result=PermissionHookResult.Denied;
        var api=typeof(TSPlayer).Assembly;
        var bouncer=api.GetType("TShockAPI.Bouncer")!;
        var open=bouncer.GetMethod("OnChestOpen",BindingFlags.Instance|BindingFlags.NonPublic)!
            .CreateDelegate<OpenHandler>(RuntimeHelpers.GetUninitializedObject(bouncer));
        var close=api.GetType("TShockAPI.GetDataHandlers")!.GetMethod("HandleChestActive",BindingFlags.Static|BindingFlags.NonPublic)!
            .CreateDelegate<StateHandler>();
        var sender=new LocalClientSender(1);
        var receiver=new ClientPacketReceiver(w);
        var player=w.Main.player[1];
        void Process(byte[] data,int cached)
        {
            ts.ActiveChest=cached;ts.TPlayer.chest=player.chest;
            var p=new GetDataEventArgs{MsgID=(MessageID)data[0],Msg=new CompatMessageBuffer{whoAmI=1,readBuffer=data},Index=1,Length=data.Length-1};
            guard(cfg,p,ts);
            Check(!p.Handled,"guard rejected");
            ts.TPlayer.position=player.position;
            fixed(byte* packet=data)
            {
                var info=new ReceiveBytesInfo(sender,receiver,packet,packet+data.Length);
                void* ptr=packet+1;
                if(data[0]==31)
                {
                    var check=new ReceivePacketEvent<RequestChestOpen>(in info);
                    check.Packet.ReadContent(ref ptr);
                    open(ref check);
                    Check(check.HandleMode==PacketHandleMode.None && ts.ActiveChest>=0,"TShock 31");
                }
                else
                {
                    var check=new ReceivePacketEvent<SyncPlayerChest>(in info);
                    check.Packet.ReadContent(ref ptr);
                    close(ref check);
                    Check(check.HandleMode==PacketHandleMode.None && ts.ActiveChest==-1,"TShock 33");
                }
            }
            data.CopyTo(buffer.readBuffer,0);buffer.ResetReader();buffer.GetData(w,0,data.Length,out int kind);
            Check(kind==data[0],"packet id");
        }
        int total=0,bad=0,full=0,locked=0,trapped=0;
        foreach(var c in worldChests){
            int x=c.x,y=c.y;
            if(w.Chest.FindChest(x,y)!=c.index || w.Chest.UsingChest(c.index)>=0){bad++;continue;}
            if(!c.item.Any(it=> it?.stack>0))continue;
            full++;
            if(w.Chest.IsLocked(x,y)){locked++;continue;}
            if(w.WorldGen.IsChestRigged(x,y)){trapped++;continue;}
            player.position=new Microsoft.Xna.Framework.Vector2(x*16, y*16-16);
            byte[] data=[31,(byte)x,(byte)(x>>8),(byte)y,(byte)(y>>8)];
            if(total==0){
                var other=w.Main.player[2];other.active=true;other.chest=c.index;
                Process(data,-1);
                Check(player.chest==-1 && other.chest==c.index,"occupied chest");
                other.active=false;other.chest=-1;
            }
            int stale=total==0 ? ts.ActiveChest : total%3==0 ? c.index : total%3==1 ? -2 : -1;
            Process(data,stale);
            Check(player.chest==c.index,"wild chest inaccessible "+c.index+" actual="+player.chest);
            Process([33,255,255,0,0,0,0,0],c.index);
            Check(player.chest==-1 && w.Chest.UsingChest(c.index)==-1,"close");
            total++;
        }
        Console.WriteLine($"stored={worldChests.Length} missing={bad} withItems={full} lockedSkipped={locked} trappedSkipped={trapped} guard+TShock+native31/33={total}");
        Check(bad==0 && total>0,"wild chest lookup");
    }
    static void Sections(ServerContext w,int cx,int cy,Assembly zip)
    {
        const BindingFlags Methods=BindingFlags.Instance|BindingFlags.NonPublic;
        var routerType=typeof(WorldSwitchRouterPlugin);
        var attach=routerType.GetMethod("AttachSections",Methods)!.CreateDelegate<Action<WorldSwitchRouterPlugin>>();
        var retire=routerType.GetMethod("Retire",Methods)!.CreateDelegate<Action<WorldSwitchRouterPlugin>>();
        var inflate=zip.GetType("Ionic.Zlib.DeflateStream")!;
        var decode=Enum.Parse(zip.GetType("Ionic.Zlib.CompressionMode")!,"Decompress");
        byte[] Decode(byte[] encoded)
        {
            using var ms=new MemoryStream(encoded);
            using var raw=(Stream)Activator.CreateInstance(inflate,ms,decode,true)!;
            using var dst=new MemoryStream();raw.CopyTo(dst);return dst.ToArray();
        }
        var packet=new MemoryStream(131072);
        byte[] Encode(int x,int y,short width=200)
        {
            packet.Position=0;packet.SetLength(0);
            w.NetMessage.CompressTileBlock(x*200,y*150,width,150,packet);
            return packet.ToArray();
        }
        var sample=new List<(int x,int y)>();
        for(int x=Math.Max(0,cx-2);x<Math.Min(w.Main.maxSectionsX,cx+3);x++)
            for(int y=Math.Max(0,cy-1);y<Math.Min(w.Main.maxSectionsY,cy+2);y++)sample.Add((x,y));
        List<(int x,int y)> all=sample.Concat(w.Main.chest.Where(c=>c!=null).Take(12).Select(c=>(c.x/200,c.y/150)))
            .Concat(w.Main.sign.Where(s=>s!=null).Take(6).Select(s=>(s.x/200,s.y/150)))
            .Concat(w.TileEntity.ByID.Values.Take(6).Select(t=>(t.Position.X/200,t.Position.Y/150)))
            .Concat(new[]{(0,cy),(1,cy),(w.Main.maxSectionsX-1,cy),(cx,w.Main.maxSectionsY-2)}).Distinct().ToList();
        var before=all.Select(p=>Encode(p.x,p.y)).ToArray();
        var partial=Encode(cx,cy,100);
        var router=new WorldSwitchRouterPlugin();
        attach(router);attach(router);
        Check(Encode(cx,cy,100).SequenceEqual(partial),"nonstandard size");
        var after=all.Select(p=>Encode(p.x,p.y)).ToArray();
        Check(!after[0].SequenceEqual(before[0]),"hook inactive");
        int max=0;
        for(int i=0;i<all.Count;i++){
            byte[] expected=Decode(before[i]),actual=Decode(after[i]);
            Check(expected.SequenceEqual(actual),"Ionic mismatch "+all[i]);
            Check(after[i].Length+3<=65535,"packet overflow");
            max=Math.Max(max,after[i].Length);
        }
        var next=new WorldSwitchRouterPlugin();attach(next);
        Check(Encode(sample[0].x,sample[0].y).SequenceEqual(after[0]),"double encoding");
        retire(router);retire(router);attach(router);
        Check(Encode(sample[0].x,sample[0].y).SequenceEqual(after[0]),"handoff");
        retire(next);
        Check(Encode(sample[0].x,sample[0].y).SequenceEqual(before[0]),"detach");
        Console.WriteLine($"PASS Ionic+byte comparison={all.Count} maxBytes={max} reload=ok");
        long Batch()
        {
            long sum=0;
            foreach(var p in sample){
                packet.Position=3;
                w.NetMessage.CompressTileBlock(p.x*200,p.y*150,200,150,packet);
                sum+=packet.Position-3;
            }
            return sum;
        }
        var sw=new System.Diagnostics.Stopwatch();
        var original=new List<double>(25);var proposed=new List<double>(25);
        long oldAlloc=0,newAlloc=0,oldBytes=0,newBytes=0;
        for(int i=-4;i<21;i++){
            var active=new WorldSwitchRouterPlugin();
            void Run(bool fast){
                if(fast)attach(active);
                long a=GC.GetAllocatedBytesForCurrentThread();
                sw.Restart();long size=Batch();sw.Stop();
                long allocated=GC.GetAllocatedBytesForCurrentThread()-a;
                if(fast)retire(active);
                if(i<0)return;
                if(fast){proposed.Add(sw.Elapsed.TotalMilliseconds);newAlloc+=allocated;newBytes=size;}
                else{original.Add(sw.Elapsed.TotalMilliseconds);oldAlloc+=allocated;oldBytes=size;}
            }
            Run(i%2==0);Run(i%2!=0);
        }
        original.Sort();proposed.Sort();
        Console.WriteLine($"{sample.Count} sections old median={original[10]:F2}ms p95={original[19]:F2}ms bytes={oldBytes} alloc={oldAlloc/21}");
        Console.WriteLine($"{sample.Count} sections new median={proposed[10]:F2}ms p95={proposed[19]:F2}ms bytes={newBytes} alloc={newAlloc/21}");
        Check(newAlloc<oldAlloc/2 && newBytes<oldBytes*1.10,"section budget");
    }
    static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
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
        return world;
    }
}
