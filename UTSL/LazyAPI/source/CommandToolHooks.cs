using Terraria;
using TShockAPI;
using TShockAPI.Hooks;
using TrProtocol.NetPackets;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;
using CommandTool;

namespace LazyAPI;

public abstract class CommandToolHooks : HookDispatch<CommandToolHooks>
{
    internal sealed class ToolSession
    {
        internal readonly ToolCommandRunner Runner = new();
        internal readonly object Gate = new();
        internal readonly Dictionary<int, ToolPlayerState> Players = new();
        internal readonly Dictionary<ServerContext, long> Poll = new();
        internal ToolConfig Settings = new();
        internal long Generation;
        internal string Path = "";
    }
    internal static ToolSession Session = new();
    private protected override void ClearState() => Session = new();
    private protected sealed override void Attach()
    {
        Session.Runner.Bind();
        Keep(Session.Runner.Unbind);
        Bind(() => On.Terraria.WorldGenSystemContext.KillTile += RouteOnKillTile,
             () => On.Terraria.WorldGenSystemContext.KillTile -= RouteOnKillTile);
        Bind(() => On.Terraria.MessageBuffer.GetData_RootContext_int_int_refInt32 += RouteOnMessageData,
             () => On.Terraria.MessageBuffer.GetData_RootContext_int_int_refInt32 -= RouteOnMessageData);
        Bind(() => NetPacketHandler.Register<TileSquare>(RouteOnTileSquare, HandlerPriority.Highest),
             () => NetPacketHandler.UnRegister<TileSquare>(RouteOnTileSquare));
        Bind(() => NetPacketHandler.Register<HitSwitch>(RouteOnSwitch, HandlerPriority.Highest),
             () => NetPacketHandler.UnRegister<HitSwitch>(RouteOnSwitch));
        Bind(() => NetPacketHandler.Register<RequestReadSign>(RouteOnSignClick, HandlerPriority.Highest),
             () => NetPacketHandler.UnRegister<RequestReadSign>(RouteOnSignClick));
        Bind(() => NetPacketHandler.Register<ReadSign>(RouteOnSignConfirm, HandlerPriority.Highest),
             () => NetPacketHandler.UnRegister<ReadSign>(RouteOnSignConfirm));
        Bind(() => NetPacketHandler.Register<TileChange>(RouteOnTile, HandlerPriority.Highest),
             () => NetPacketHandler.UnRegister<TileChange>(RouteOnTile));
        Bind(() => UnifierApi.EventHub.Chat.MessageEvent.Register(RouteOnHidden, HandlerPriority.Highest),
             () => UnifierApi.EventHub.Chat.MessageEvent.UnRegister(RouteOnHidden));
        Bind(() => UnifierApi.EventHub.Game.PostUpdate.Register(RouteOnUpdate, HandlerPriority.Lowest),
             () => UnifierApi.EventHub.Game.PostUpdate.UnRegister(RouteOnUpdate));
        Bind(() => GeneralHooks.ReloadEvent += RouteOnReload,
             () => GeneralHooks.ReloadEvent -= RouteOnReload);
    }

    protected abstract void OnHidden(ref ReadonlyEventArgs<MessageEvent> args);
    private static void RouteOnHidden(ref ReadonlyEventArgs<MessageEvent> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnHidden(ref args);
    }

    protected abstract void OnUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args);
    private static void RouteOnUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnUpdate(ref args);
    }

    protected abstract void OnSwitch(ref ReceivePacketEvent<HitSwitch> args);
    private static void RouteOnSwitch(ref ReceivePacketEvent<HitSwitch> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnSwitch(ref args);
    }

    protected abstract void OnSignClick(ref ReceivePacketEvent<RequestReadSign> args);
    private static void RouteOnSignClick(ref ReceivePacketEvent<RequestReadSign> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnSignClick(ref args);
    }

    protected abstract void OnSignConfirm(ref ReceivePacketEvent<ReadSign> args);
    private static void RouteOnSignConfirm(ref ReceivePacketEvent<ReadSign> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnSignConfirm(ref args);
    }

    protected abstract void OnTile(ref ReceivePacketEvent<TileChange> args);
    private static void RouteOnTile(ref ReceivePacketEvent<TileChange> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnTile(ref args);
    }

    protected abstract void OnTileSquare(ref ReceivePacketEvent<TileSquare> args);
    private static void RouteOnTileSquare(ref ReceivePacketEvent<TileSquare> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnTileSquare(ref args);
    }

    protected abstract void OnReload(ReloadEventArgs args);
    private static void RouteOnReload(ReloadEventArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.OnReload(args);
    }

    protected abstract void OnMessageData(On.Terraria.MessageBuffer.orig_GetData_RootContext_int_int_refInt32 orig, MessageBuffer self,RootContext root,int start,int length,out int messageType);
    private static void RouteOnMessageData(On.Terraria.MessageBuffer.orig_GetData_RootContext_int_int_refInt32 orig, MessageBuffer self,RootContext root,int start,int length,out int messageType)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, root, start, length, out messageType); return; }
        lease.Handler.OnMessageData(orig, self, root, start, length, out messageType);
    }

    protected abstract void OnKillTile(On.Terraria.WorldGenSystemContext.orig_KillTile orig, WorldGenSystemContext self,int x,int y,bool fail,bool effectOnly,bool noItem);
    private static void RouteOnKillTile(On.Terraria.WorldGenSystemContext.orig_KillTile orig, WorldGenSystemContext self,int x,int y,bool fail,bool effectOnly,bool noItem)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, x, y, fail, effectOnly, noItem); return; }
        lease.Handler.OnKillTile(orig, self, x, y, fail, effectOnly, noItem);
    }

    protected abstract void SignEdited(in ReceivePacketEvent<ReadSign> args,PacketHandleMode mode);
    protected static void RouteSignEdited(in ReceivePacketEvent<ReadSign> args,PacketHandleMode mode)
    {
        using var lease = new Lease();
        lease.Handler?.SignEdited(args, mode);
    }

    protected abstract void EntityEdited(in ReceivePacketEvent<TileChange> args,PacketHandleMode mode);
    protected static void RouteEntityEdited(in ReceivePacketEvent<TileChange> args,PacketHandleMode mode)
    {
        using var lease = new Lease();
        lease.Handler?.EntityEdited(args, mode);
    }

    protected abstract void SquareEdited(in ReceivePacketEvent<TileSquare> args,PacketHandleMode mode);
    protected static void RouteSquareEdited(in ReceivePacketEvent<TileSquare> args,PacketHandleMode mode)
    {
        using var lease = new Lease();
        lease.Handler?.SquareEdited(args, mode);
    }
}
