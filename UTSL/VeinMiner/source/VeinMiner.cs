using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using Pigeon.Rewards;
using Terraria;
using Terraria.ID;
using TrProtocol.Models;
using TrProtocol.NetPackets;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Plugins;
using UnifierTSL.PluginService;
using UnifierTSL.Servers;

namespace VeinMiner;

[PluginMetadata("VeinMiner","2.0.1","Megghy, YSpoof, Maxthegreat99, 肝帝熙恩, Cai / Pigeon","同矿连挖，原版掉落")]
public sealed class VeinMiner : BasePlugin,IHotReloadPlugin
{
    private const string Permission="veinminer";
    private const string Preference="Pigeon.VeinMiner.v2";
    private const string Busy="矿脉正在处理，请稍后再试。";
    private readonly RewardActivity activity=new();
    private readonly ConditionalWeakTable<ServerContext,State> worlds=new();
    private readonly Command toggle;
    private int jobs;
    public VeinMiner()
    {
        toggle=new Command(Permission,Toggle,"vm","veinminer","连锁挖矿")
            {AllowServer=false,HelpText="/vm 开启或关闭同种矿石连挖，默认关闭。"};
    }

    private sealed class State(Guid map)
    {
        internal readonly Guid Map=map;
        internal readonly OreMarks Marks=new(TShock.SavePath,map);
        internal readonly Queue<Job> Pending=new();
        internal readonly HashSet<int> Slots=new();
    }

    private sealed class Job(TSPlayer player,int x,int y,int type,Item tool)
    {
        internal readonly TSPlayer Player=player;
        internal readonly WorldVisit Visit=new(player);
        internal readonly int Slot=player.TPlayer.selectedItem;
        internal readonly int ItemId=tool.type, Power=tool.pick, Type=type;
        internal readonly long Until=Environment.TickCount64+3000;
        internal readonly Vein Search=new(x,y);
    }

    private static bool Enabled(TSPlayer p)=>p.GetData<Tuple<object,bool>>(Preference) is { Item2:true } pref &&
        ReferenceEquals(pref.Item1,p.Account);
    private static bool Ready(TSPlayer p,ServerContext w)=>w.IsRunning && p.RealPlayer && p.Active &&
        p.IsLoggedIn && p.Account!=null && !p.Dead && !p.TPlayer.dead && !p.TPlayer.ghost &&
        p.ConnectionAlive && p.FinishedHandshake && !p.SilentKickInProgress && !p.IsBeingDisabled() &&
        p.GetCurrentServer()==w && ReferenceEquals(TShock.Players[p.Index],p);

    private void Toggle(CommandArgs a)
    {
        using var lease=activity.Enter();
        if(lease==null || a.Player is not {} p || a.Server is not {} w || !Ready(p,w) || !p.HasPermission(Permission))return;
        bool? enable=a.Parameters.Count switch {
            0=>!Enabled(p),
            1=>a.Parameters[0].ToLowerInvariant() switch {"开启" or "on"=>true,"关闭" or "off"=>false,_=>null},
            _=>null
        };
        if(enable==null){p.SendInfoMessage("/vm 切换，或 /vm 开启、/vm 关闭");return;}
        p.SetData(Preference,Tuple.Create((object)p.Account,enable.Value));
        p.SendInfoMessage(enable.Value?"连锁挖矿已开启 · 每次最多 64 格，掉落在矿脉处。":"连锁挖矿已关闭。");
    }

    private static bool Progress(ServerContext w,int type)=>Vein.Progress(type,w.Main.hardMode,
        w.NPC.downedMechBoss1 && w.NPC.downedMechBoss2 && w.NPC.downedMechBoss3);
    private static bool Allowed(ServerContext w,State state,TSPlayer p,int x,int y,int type,int power)
    {
        if(!w.WorldGen.InWorld(x,y,3) || Math.Abs(p.TileX-x)>24 || Math.Abs(p.TileY-y)>24)return false;
        var t=w.Main.tile[x,y];
        if(!t.nactive() || t.type!=type || t.actuator() || t.anyWire() || t.color()!=0 ||
            t.invisibleBlock() || t.fullbrightBlock() || t.halfBrick() || t.slope()!=0 ||
            state.Marks.Blocked(x,y) || !p.HasBuildPermission(x,y,false) ||
            p.GetCurrentSettings().SpawnProtection && TShockAPI.Utils.IsInSpawn(w,x,y) ||
            !w.WorldGen.CanKillTile(x,y) || p.TPlayer.GetPickaxeDamage(w,x,y,power,0,t)<=0)return false;
        // Do not remove supports under or beside furniture, wiring or suspended objects.
        for(int i=x-1;i<=x+1;i++)for(int j=y-1;j<=y+1;j++)
        {
            var near=w.Main.tile[i,j];
            if(near.active() && (near.type>=Main.tileFrameImportant.Length || Main.tileFrameImportant[near.type]))return false;
        }
        return true;
    }

    private void Observe(ref ReceivePacketEvent<TileChange> e)
    {
        if(e.HandleMode!=PacketHandleMode.None || activity.Closed || !e.Server.Dispatcher.CheckAccess())return;
        bool place=e.Packet.ChangeType is TileEditAction.PlaceTile or TileEditAction.ReplaceTile;
        if(place?!Vein.Ore(e.Packet.TileType):e.Packet.ChangeType!=TileEditAction.KillTile || e.Packet.TileType!=0)return;
        var w=e.Server;
        int x=e.Packet.Position.X,y=e.Packet.Position.Y;
        if(!w.WorldGen.InWorld(x,y,3) || w.Main.ActiveWorldFileData?.UniqueId is not {} map || map==Guid.Empty)return;
        var p=TShock.Players[e.Who];
        if(!place && (p==null || !Enabled(p) || !Ready(p,w)))return;
        using var lease=activity.Enter();
        if(lease==null)return;
        try
        {
            var state=worlds.GetValue(w,_=>new(map));
            if(state.Map!=map)return;
            var tile=w.Main.tile[x,y];
            if(place)
            {
                if(tile.active() && tile.type==e.Packet.TileType)return;
                e.PacketProcessed+=Placed;
                return;
            }
            int type=tile.type;
            if(!tile.active() || !Vein.Ore(type) || !Progress(w,type) || state.Slots.Contains(e.Who) ||
               !p!.HasPermission(Permission) || p.TPlayer.HeldItem is not {pick:>0,stack:>0} tool ||
               !Allowed(w,state,p,x,y,type,tool.pick))return;
            var job=new Job(p,x,y,type,tool);
            e.PacketProcessed+=(in ReceivePacketEvent<TileChange> final,PacketHandleMode mode)=>{
                if(mode==PacketHandleMode.Cancel || w.Main.tile[x,y].active() || !job.Visit.Current ||
                   final.Packet.Position.X!=x || final.Packet.Position.Y!=y || final.Packet.ChangeType!=TileEditAction.KillTile)return;
                using var ack=activity.Enter();
                if(ack==null || !state.Slots.Add(job.Player.Index))return;
                state.Pending.Enqueue(job);
                Interlocked.Increment(ref jobs);
            };
        }
        catch(Exception ex){Report(ex);}
    }

    private void Placed(in ReceivePacketEvent<TileChange> e,PacketHandleMode mode)
    {
        if(mode==PacketHandleMode.Cancel || !worlds.TryGetValue(e.Server,out var state))return;
        int x=e.Packet.Position.X,y=e.Packet.Position.Y;
        if(!e.Server.WorldGen.InWorld(x,y,3))return;
        var tile=e.Server.Main.tile[x,y];
        if(tile.active() && Vein.Ore(tile.type))state.Marks.Add(x,y);
    }

    private static void Report(Exception ex)=>UnifierApi.Logger.Warning("[VeinMiner] 已中止本次连挖 "+ex.GetType().Name);
    private static bool Mine(ServerContext w,State state,Job job)
    {
        var p=job.Player;
        if(Environment.TickCount64>job.Until || !job.Visit.Current || !Ready(p,w) || !Enabled(p) || !p.HasPermission(Permission) ||
           w.Main.ActiveWorldFileData?.UniqueId!=state.Map || !Progress(w,job.Type) ||
           job.Slot!=p.TPlayer.selectedItem || p.TPlayer.HeldItem is not {stack:>0} tool ||
           tool.type!=job.ItemId || tool.pick!=job.Power)return false;
        int left=int.MaxValue,top=int.MaxValue,right=-1,bottom=-1;
        try
        {
            job.Search.Step((x,y)=>{
                if(!Allowed(w,state,p,x,y,job.Type,job.Power))return false;
                w.WorldGen.KillTile(x,y,false,false,false);
                if(w.Main.tile[x,y].active())return false;
                left=Math.Min(left,x);top=Math.Min(top,y);
                right=Math.Max(right,x);bottom=Math.Max(bottom,y);
                return true;
            });
        }
        finally
        {
            if(right>=left)w.NetMessage.SendTileSquare(-1,left-1,top-1,right-left+3,bottom-top+3,TileChangeType.None);
        }
        return !job.Search.Done;
    }

    private void Tick(ref ReadonlyNoCancelEventArgs<ServerEvent> e)
    {
        var w=e.Content.Server;
        if(!worlds.TryGetValue(w,out var state) || state.Pending.Count==0)return;
        using var lease=activity.Enter();
        if(lease==null)return;
        // Round-robin: at most one slice in this world per tick, even when many players mine.
        var job=state.Pending.Dequeue();
        try{if(Mine(w,state,job)){state.Pending.Enqueue(job);return;}}
        catch(Exception ex){Report(ex);}
        state.Slots.Remove(job.Player.Index);
        Interlocked.Decrement(ref jobs);
    }
    // A concurrent /help or /vm may still enumerate the previous command snapshot.
    private void Publish(bool add)
    {
        while(true)
        {
            var old=Volatile.Read(ref Commands.ChatCommands);
            if(add && Commands.GetRegisteredCommands().Any(c=>c.Names.Intersect(toggle.Names,StringComparer.OrdinalIgnoreCase).Any()))
                throw new InvalidOperationException("连锁挖矿指令名称已被占用。");
            var next=new List<Command>(old);
            if(add)next.Add(toggle);
            else if(!next.Remove(toggle))return;
            if(ReferenceEquals(Interlocked.CompareExchange(ref Commands.ChatCommands,next,old),old))return;
        }
    }
    private void Attach()
    {
        if(!activity.Closed)return;
        Publish(true);
        try
        {
            NetPacketHandler.Register<TileChange>(Observe,HandlerPriority.Normal);
            UnifierApi.EventHub.Game.PostUpdate.Register(Tick,HandlerPriority.Normal);
            activity.Open();
        }
        catch
        {
            UnifierApi.EventHub.Game.PostUpdate.UnRegister(Tick);
            NetPacketHandler.UnRegister<TileChange>(Observe);
            Publish(false);
            throw;
        }
    }
    public override Task InitializeAsync(IPluginConfigRegistrar configRegistrar,
        ImmutableArray<PluginInitInfo> priorInitializations,CancellationToken cancellationToken=default)
    { Attach(); return Task.CompletedTask; }

    public override Task ShutdownAsync(CancellationToken cancellationToken=default)
    {
        if(activity.Closed)return Task.CompletedTask;
        if(!activity.TryClose())throw new InvalidOperationException(Busy);
        if(Volatile.Read(ref jobs)!=0){activity.Open();throw new InvalidOperationException(Busy);}
        UnifierApi.EventHub.Game.PostUpdate.UnRegister(Tick);
        NetPacketHandler.UnRegister<TileChange>(Observe);
        Publish(false);
        worlds.Clear();
        return Task.CompletedTask;
    }
    public ValueTask<HotReloadExportResult> ExportHotReloadStateAsync(HotReloadExportContext context,CancellationToken token=default)=>
        ValueTask.FromResult(context.SchemaVersion!=1?HotReloadExportResult.Reject(HotReloadReasonCode.UnsupportedSchema):
            !activity.Idle || Volatile.Read(ref jobs)!=0?HotReloadExportResult.Reject(HotReloadReasonCode.RejectedByOld,Busy):
            HotReloadExportResult.Success(new JObject()));
    public Task<HotReloadPrepareResult> PrepareHotReloadAsync(HotReloadPrepareContext context,CancellationToken token=default)=>
        Task.FromResult(context.Envelope.SchemaVersion==1?HotReloadPrepareResult.Success():
            HotReloadPrepareResult.Reject(HotReloadReasonCode.UnsupportedSchema));
    public Task<HotReloadActivateResult> ActivateHotReloadAsync(HotReloadActivateContext context,CancellationToken token=default)
    { Attach();return Task.FromResult(HotReloadActivateResult.Success()); }
    public Task<HotReloadAbortResult> ResumeAfterHotReloadAbortAsync(HotReloadAbortContext context,CancellationToken token=default)
    { Attach();return Task.FromResult(HotReloadAbortResult.Success()); }
}
