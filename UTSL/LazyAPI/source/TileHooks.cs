#nullable disable annotations
using Terraria;
using TShockAPI;
using TShockAPI.Hooks;
using TrProtocol.NetPackets;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;
using TileHelper;

namespace LazyAPI;

public abstract class TileHooks : HookDispatch<TileHooks>
{
    internal static TileSession Session = new();
    private protected override void ClearState() => Session = new();
    private protected sealed override void Attach()
    {
        Bind(() => NetPacketHandler.Register<HitSwitch>(RouteOnSwitch, HandlerPriority.Highest),
             () => NetPacketHandler.UnRegister<HitSwitch>(RouteOnSwitch));
        Bind(() => UnifierApi.EventHub.Game.PostUpdate.Register(RouteOnUpdate, HandlerPriority.Lowest),
             () => UnifierApi.EventHub.Game.PostUpdate.UnRegister(RouteOnUpdate));
        Bind(() => UnifierApi.EventHub.Game.IdleUpdate.Register(RouteOnIdle, HandlerPriority.Lowest),
             () => UnifierApi.EventHub.Game.IdleUpdate.UnRegister(RouteOnIdle));
        Bind(() => PlayerHooks.PlayerPostLogin += RouteJoined,
             () => PlayerHooks.PlayerPostLogin -= RouteJoined);
        Bind(() => PlayerHooks.PlayerLogout += RouteLeft,
             () => PlayerHooks.PlayerLogout -= RouteLeft);
        Bind(() => GeneralHooks.ReloadEvent += RouteOnReload,
             () => GeneralHooks.ReloadEvent -= RouteOnReload);
        Register(new Command("tilehelper.command", RouteOnThCommand, "th", "tile")
        {
            HelpText = "/th reload | build [now] [世界名] | worlds | origin [世界名] | offset set <x> <y> | save <区域名> <文件名> | load <文件名> <x> <y> | loadspawn <文件名> <x> <y> <出生X> <出生Y>"
        });
    }

    protected abstract void OnIdle(ref ReadonlyNoCancelEventArgs<ServerEvent> args);
    private static void RouteOnIdle(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnIdle(ref args);
    }

    protected abstract void OnSwitch(ref ReceivePacketEvent<HitSwitch> args);
    private static void RouteOnSwitch(ref ReceivePacketEvent<HitSwitch> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnSwitch(ref args);
    }

    protected abstract void OnUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args);
    private static void RouteOnUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        using var lease = new Lease();
        lease.Handler?.OnUpdate(ref args);
    }

    protected abstract void OnReload(ReloadEventArgs e);
    private static void RouteOnReload(ReloadEventArgs e)
    {
        using var lease = new Lease();
        lease.Handler?.OnReload(e);
    }

    protected abstract void OnThCommand(CommandArgs args);
    private static void RouteOnThCommand(CommandArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.OnThCommand(args);
    }

    protected abstract void Joined(PlayerPostLoginEventArgs args);
    private static void RouteJoined(PlayerPostLoginEventArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.Joined(args);
    }

    protected abstract void Left(PlayerLogoutEventArgs args);
    private static void RouteLeft(PlayerLogoutEventArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.Left(args);
    }
}

// The session contains data only. No references to the replaceable services.
internal sealed class TileSession
{
    internal global::TileHelper.Config Config = null!;
    internal global::TileHelper.PluginState State = null!;
    internal readonly CooldownTracker Cooldowns = new();
    internal readonly Dictionary<ServerContext, Guid> Ready = new();
    internal readonly Dictionary<ServerContext, long> Retry = new(), Poll = new();
    internal readonly object Gate = new();
    internal readonly Dictionary<string, SwitchCommandConfig> Switches = new();
    internal readonly List<AbsRect> Rects = new();
    internal readonly int[] PlayerRect = Enumerable.Repeat(-1, 256).ToArray();
    internal readonly RectState[] PlayerState = new RectState[256];
    internal readonly DateTime[] EnterTime = new DateTime[256];

    internal enum RectState
    {
        Unset,
        Doing,
        Completed
    }

    internal sealed class AbsRect
    {
        public string WorldKey;

        public int XMin;

        public int XMax;

        public int YMin;

        public int YMax;

        public RegionTriggerConfig Cfg;

        public bool Contains(int x, int y)
        {
            if (x >= XMin && x <= XMax && y >= YMin)
            {
                return y <= YMax;
            }
            return false;
        }
    }
}
