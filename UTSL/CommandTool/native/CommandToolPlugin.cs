using System.Collections.Immutable;
using Terraria;
using TrProtocol.NetPackets;
using TShockAPI;
using TShockAPI.Hooks;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Plugins;
using UnifierTSL.Servers;


namespace CommandTool;

[PluginMetadata("CommandTool","2.6.1","Pigeon-X","UTSL 原生指令工具，输入 /工具 分类管理开关、区域和标牌。配置只手动重载。")]
public sealed partial class CommandToolPlugin:LazyAPI.CommandToolHooks, IHotReloadPlugin
{
    private const int MovedByCommandSuppressMs = 3000;
    private readonly object _gate=Session.Gate;
    private readonly Dictionary<int,ToolPlayerState> _players=Session.Players;
    private readonly Dictionary<ServerContext,long> _poll=Session.Poll;
    private volatile ToolConfig _settings=new();
    private IPluginConfigHandle<ToolConfig>? _handle;
    private ToolCommandRunner _runner=Session.Runner;
    private volatile bool _running;
    private long _generation;
    public override int InitializationOrder=>TShock.Order+1;
    private int executing;
    protected override bool CanRetire() => Volatile.Read(ref executing) == 0;
    protected override bool WaitFor(string name) => name switch
    {
        "SignCommand" => throw new InvalidOperationException("请先停用旧 SignCommand，避免双重执行。"),
        "TShock" => true, _ => false
    };

    protected override void LoadCandidate()
    {
        lock (_gate)
        {
            _settings=Session.Settings;
            _generation=Session.Generation;
            _running=true;
        }
    }

    protected override async Task InitializeColdAsync(IPluginConfigRegistrar registrar, CancellationToken cancellationToken)
    {
        _handle=registrar.CreateConfigRegistration<ToolConfig>("CommandTool.v2.json",ConfigFormat.NewtonsoftJson)
            .WithDefault(static()=>new()).OnDeserializationFailure(DeserializationFailureHandling.ReturnNewInstance,false)
            // 外部改文件不自动重读；只有 /工具 重载 或 /reload 才重新加载。
            .TriggerReloadOnExternalChange(false).Complete();
        await _handle.RequestAsync(cancellationToken:cancellationToken).ConfigureAwait(false);
        Apply(ToolConfigStore.Read(_handle.FilePath));
        Session.Path=_handle.FilePath;
        _running=true;
    }
    private void Reload()
    {
        lock(_gate)
        {
            var path=_handle?.FilePath??Session.Path;
            if(path.Length==0)return;
            try
            {
                var next=ToolConfigStore.Read(path);
                _handle?.ModifyInMemory(_=>next);Apply(next);
            }
            catch(Exception e)
            {
                UnifierApi.Logger.Warning("[CommandTool] 无效配置保留旧版本："+e.Message);
            }
        }
    }
    protected override void OnReload(ReloadEventArgs args){try{Reload();}catch(Exception e){UnifierApi.Logger.Warning("[CommandTool] 重载失败："+e.Message);}}
    private void Apply(ToolConfig config)
    {
        var next=ToolValidation.Snapshot(config);
        lock(_gate)
        {
            _settings=Session.Settings=next;
            Session.Generation=Interlocked.Increment(ref _generation);
            _players.Clear();
            _poll.Clear();
            Changed();
        }
    }
    private void Save(ToolConfig config)
    {
        var next=ToolValidation.Snapshot(config);
        lock(_gate)
        {
            var path=_handle?.FilePath??Session.Path;
            if(path.Length==0)throw new InvalidOperationException("插件已卸载。");
            ToolConfigStore.SaveAtomic(path,next);
            _handle?.ModifyInMemory(_=>next);Apply(next);
        }
    }
    protected override void Retire()
    {
        _running=false;
        _handle=null;
    }
    private ToolPlayerState State(ToolActor actor)
    {
        lock(_gate)
        {
            _players.TryGetValue(actor.Slot,out var state);
            if(state is null||!state.Actor.Matches(actor)||state.Generation!=_generation)
            {
                long suppression=state is not null&&ReferenceEquals(state.Actor.Socket,actor.Socket)
                    &&ReferenceEquals(state.Actor.Player,actor.Player)?state.Region.SuppressUntil:0;
                _players[actor.Slot]=state=new(actor,_generation);
                state.Region.SuppressUntil=suppression;
            }
            return state;
        }
    }
    private bool Current(ToolPlayerState state)=>_running&&state.Generation==Volatile.Read(ref _generation)&&state.Actor.In(state.Actor.Source);
    private bool InWorld(ToolBinding binding,ServerContext server)=>Resolve(binding.World)==server;
    private bool Active(ToolBinding binding)=>_settings.Enabled&&binding.Enabled&&binding.Actions.Count>0;
    private PointBinding? Point(List<PointBinding> points,ServerContext server,ToolEntity entity)
        =>points.FirstOrDefault(p=>Active(p)&&InWorld(p,server)&&entity.Contains(p.X,p.Y));
    private void SuppressRegion(ToolActor actor,int milliseconds)
    {
        lock(_gate)
            if(_players.TryGetValue(actor.Slot,out var p)&&ReferenceEquals(p.Actor.Socket,actor.Socket))
            {p.Region.SuppressUntil=Environment.TickCount64+milliseconds;p.Region.Dwelling=null;}
    }
    protected override void OnUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        if(!_running)return;var server=args.Content.Server;long now=Environment.TickCount64;
        var config=_settings;if(!config.Enabled||!server.IsRunning)return;
        lock(_gate){if(_poll.GetValueOrDefault(server)>now)return;_poll[server]=now+config.PollMs;}
        for(int slot=0;slot<server.Main.player.Length&&slot<TShock.Players.Length;slot++)
        {
            var actor=ToolActor.Capture(server,slot);
            if(actor is null)
            {
                lock(_gate)if(_players.TryGetValue(slot,out var invalid)&&invalid.Actor.Source==server)invalid.Region.Reset();
                continue;
            }
            var state=State(actor);if(state.Executing)continue;
            var regions=config.Regions.Where(r=>Active(r)&&InWorld(r,server)
                &&(string.IsNullOrWhiteSpace(r.UsePermission)||actor.TS.HasPermission(r.UsePermission)));
            RegionBinding? fire;lock(_gate)fire=state.Region.Advance(regions,actor.Player.Center.X/16,actor.Player.Bottom.Y/16,now);
            if(fire is not null)Execute(state,fire);
        }
        lock(_gate)foreach(var slot in _players.Where(p=>!p.Value.Actor.Connected).Select(p=>p.Key).ToArray())_players.Remove(slot);
    }
    private void Execute(ToolPlayerState state,ToolBinding binding)
    {
        lock(_gate)
        {
            if(!Current(state)||state.Executing
                ||state.Cooldowns.GetValueOrDefault(binding.Id)>Environment.TickCount64)return;
            state.Cooldowns[binding.Id]=Environment.TickCount64+Math.Max(250,binding.CooldownMs);state.Executing=true;
        }
        Interlocked.Increment(ref executing);
        _ = RunActions(state,binding);
    }

    private async ValueTask RunActions(ToolPlayerState state, ToolBinding binding)
    {
        var source = state.Actor.Source;
        try
        {
            await source.Dispatcher.SwitchAsync();
            if (!Current(state) || (!string.IsNullOrWhiteSpace(binding.UsePermission)
                && !state.Actor.TS.HasPermission(binding.UsePermission))) return;
            foreach (var action in binding.Actions)
            {
                if (!Current(state)) return;
                if (!ToolCommandRunner.MatchesGroup(state.Actor.TS.Group, action.RequireGroup)) continue;
                var before = state.Actor.Player.position;
                bool handled = await _runner.ExecuteAsync(state.Actor.TS, source, action, () => Current(state),
                    () => _running && state.Generation == Volatile.Read(ref _generation) && state.Actor.Connected)
                    .ConfigureAwait(false);
                await source.Dispatcher.SwitchAsync();
                if (!_running || state.Generation != Volatile.Read(ref _generation) || !state.Actor.Connected) return;
                if (UnifiedServerCoordinator.GetClientCurrentlyServer(state.Actor.Slot) != source)
                {
                    SuppressRegion(state.Actor, MovedByCommandSuppressMs);
                    return;
                }
                if (!handled || !Current(state)) return;
                if (Microsoft.Xna.Framework.Vector2.DistanceSquared(before, state.Actor.Player.position) > 16)
                {
                    SuppressRegion(state.Actor, MovedByCommandSuppressMs);
                    return;
                }
            }
        }
        catch (Exception e) { UnifierApi.Logger.Warning("[CommandTool] 自动动作异常（不向玩家输出）：" + e); }
        finally { lock (_gate) state.Executing = false; Interlocked.Decrement(ref executing); }
    }

    protected override void OnSwitch(ref ReceivePacketEvent<HitSwitch> args)
    {
        if(!_running)return;var actor=ToolActor.Capture(args.Server,args.Who);if(actor is null)return;
        int x=args.Packet.Position.X,y=args.Packet.Position.Y;
        if(!ToolEntities.Near(actor,x,y))return;var entity=ToolEntities.Switch(args.Server,x,y);if(entity is null)return;
        var state=State(actor);
        if(Select(state,"开关",entity.Value)) {args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;return;}
        var binding=Point(_settings.Switches,args.Server,entity.Value);
        if(binding is not null)Execute(state,binding); // 只执行指令；机械行为仍交给原版。
    }
    protected override void OnSignClick(ref ReceivePacketEvent<RequestReadSign> args)
    {
        if(!_running)return;var actor=ToolActor.Capture(args.Server,args.Who);if(actor is null)return;
        int x=args.Packet.Position.X,y=args.Packet.Position.Y;
        if(!ToolEntities.Near(actor,x,y))return;var entity=ToolEntities.Sign(args.Server,x,y);if(entity is null)return;
        var state=State(actor);
        if(Select(state,"标牌",entity.Value)) {args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;return;}
        var binding=Point(_settings.Signs,args.Server,entity.Value);
        if(binding is null||!_settings.SignClick)return;
        args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;
        state.ConfirmX=entity.Value.X;state.ConfirmY=entity.Value.Y;state.ConfirmSuppressUntil=Environment.TickCount64+30000;
        if(!_settings.StrictSignText||binding.Text is null||binding.Text==entity.Value.Text)Execute(state,binding);
    }
    protected override void OnSignConfirm(ref ReceivePacketEvent<ReadSign> args)
    {
        if(!_running)return;var actor=ToolActor.Capture(args.Server,args.Who,false);if(actor is null)return;
        int x=args.Packet.Position.X,y=args.Packet.Position.Y;
        int signSlot=args.Packet.SignSlot;
        var indexed=signSlot>=0&&signSlot<args.Server.Main.sign.Length?args.Server.Main.sign[signSlot]:null;
        var indexedBinding=indexed is null?null:Point(_settings.Signs,args.Server,new ToolEntity(indexed.x,indexed.y,2,2,signSlot,indexed.text));
        var entity=ToolEntities.Sign(args.Server,x,y);
        if(indexedBinding is not null&&(entity is null||entity.Value.SignIndex!=signSlot))
        {args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;return;}
        if(entity is null)return;
        var binding=Point(_settings.Signs,args.Server,entity.Value);if(binding is null)return;
        if(entity.Value.SignIndex!=signSlot)
        {args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;return;}
        if(!ToolEntities.Near(actor,x,y)) {args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;return;}
        string incoming=args.Packet.Text??"";
        if(incoming!=entity.Value.Text)
        {
            if(!_settings.ProtectSigns||CanEdit(actor.TS,"标牌")) {args.PacketProcessed+=RouteSignEdited;return;}
            args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;
            actor.TS.SendData(TrProtocol.MessageID.SignNew,"",entity.Value.SignIndex,byte.MaxValue);return;
        }
        args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;
        var state=State(actor);
        if(state.SelectionUntil>Environment.TickCount64&&state.SelectedKind=="标牌"&&state.SelectedX==entity.Value.X&&state.SelectedY==entity.Value.Y)return;
        if(state.ConfirmSuppressUntil>Environment.TickCount64&&state.ConfirmX==entity.Value.X&&state.ConfirmY==entity.Value.Y)return;
        if(_settings.SignConfirm&&(!_settings.StrictSignText||binding.Text is null||binding.Text==entity.Value.Text))Execute(state,binding);
    }
    protected override void SignEdited(in ReceivePacketEvent<ReadSign> args,PacketHandleMode mode)
    {
        if(mode==PacketHandleMode.Cancel||!_running)return;
        var entity=ToolEntities.Sign(args.Server,args.Packet.Position.X,args.Packet.Position.Y);if(entity is null)return;
        var server=args.Server;
        var copy=ToolValidation.Snapshot(_settings);var bound=copy.Signs.FirstOrDefault(p=>p.Enabled&&InWorld(p,server)&&entity.Value.Contains(p.X,p.Y));
        if(bound is null)return;bound.Text=entity.Value.Text;Save(copy);
    }
    private bool CanEdit(TSPlayer player,string kind)=>player.HasPermission(_settings.EditPermission)
        ||(kind=="标牌"&&!string.IsNullOrWhiteSpace(_settings.LegacySignEditPermission)&&player.HasPermission(_settings.LegacySignEditPermission));
    protected override void OnTile(ref ReceivePacketEvent<TileChange> args)
    {
        if(!_running||!_settings.Enabled)return;var actor=ToolActor.Capture(args.Server,args.Who,false);if(actor is null)return;
        int x=args.Packet.Position.X,y=args.Packet.Position.Y;
        // 选区期间该玩家不能挖/改图格，防止设置set1/set2时顺手把方块敲掉。
        if(State(actor).Corner is not null)
        {args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;actor.TS.SendTileSquareCentered(x,y,4);return;}
        bool blocked=false;string? kind=null;
        var sign=ToolEntities.Sign(args.Server,x,y);
        if(_settings.ProtectSigns&&sign is { } s&&Point(_settings.Signs,args.Server,s) is not null){kind="标牌";blocked=!CanEdit(actor.TS,kind);}
        var lever=ToolEntities.Switch(args.Server,x,y,true);
        if(_settings.ProtectSwitches&&lever is { } l&&Point(_settings.Switches,args.Server,l) is not null){kind="开关";blocked|=!CanEdit(actor.TS,kind);}
        // 区域本身及向外配置格数不可破坏；管理员仍需commandtool.edit。
        if(!blocked&&_settings.ProtectRegions&&!CanEdit(actor.TS,"区域")&&RegionProtectsAt(args.Server,x,y))
        {kind="区域";blocked=true;}
        if(blocked) {args.HandleMode=PacketHandleMode.Cancel;args.StopPropagation=true;actor.TS.SendTileSquareCentered(x,y,4);}
        else if(kind is not null)args.PacketProcessed+=RouteEntityEdited;
    }
    protected override void EntityEdited(in ReceivePacketEvent<TileChange> args,PacketHandleMode mode)
    {
        if(mode==PacketHandleMode.Cancel||!_running)return;
        int x=args.Packet.Position.X,y=args.Packet.Position.Y;var copy=ToolValidation.Snapshot(_settings);bool changed=false;
        var server=args.Server;
        foreach(var item in copy.Signs.Concat(copy.Switches).Where(p=>p.Enabled&&InWorld(p,server)&&Math.Abs(p.X-x)<=1&&Math.Abs(p.Y-y)<=1))
        {
            bool isSign=copy.Signs.Contains(item);var entity=isSign?ToolEntities.Sign(args.Server,item.X,item.Y):ToolEntities.Switch(args.Server,item.X,item.Y);
            if(entity is null){item.Enabled=false;changed=true;}
        }
        if(changed)Save(copy);
    }
    private static ServerContext? Resolve(string name)
    {
        var matches=UnifiedServerCoordinator.Servers.Where(s=>s.Name.Equals(name,StringComparison.OrdinalIgnoreCase)
            ||string.Equals(s.worldDataProvider?.WorldFileName,name,StringComparison.OrdinalIgnoreCase)).Distinct().ToArray();
        return matches.Length==1?matches[0]:null;
    }
}
