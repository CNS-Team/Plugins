using EdgeStitch.Core;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.GameContent;
using TShockAPI;
using TrProtocol.NetPackets;
using UnifierTSL;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

namespace EdgeStitch;

/// <summary>UTSL local travel only. Resolve the destination on its owning world after spawn.</summary>
public static class WorldTravel
{
    internal static volatile EdgeTransferManager? Current;

    /// <summary>Optional gameplay gate for all mainland transfers, including /go and edges.
    /// 保留普通服可选检查。必需模式另查 AppDomain 的 RPG 准入，旧委托不能替代它。</summary>
    public static Func<TSPlayer, ServerContext, string?>? Admission { get; set; }
    public static bool Mainland(ServerContext world) =>
        Current?.Config.WorldChain.Contains(world.Name, StringComparer.OrdinalIgnoreCase) == true;

    public static bool Go(TSPlayer actor, ServerContext target,
        Func<ServerContext, TSPlayer, Vector2?> resolve, Action<TSPlayer>? arrived = null) =>
        Current?.Travel(actor, target, resolve, arrived, 6) == true;

    internal static void OnItem(ref ReceivePacketEvent<TeleportationPotion> args)
    {
        var manager = Current;
        var cfg = manager?.Config;
        if (cfg is not { Enabled: true, OceanTravel: true } || args.Packet.Style != 1 ||
            args.HandleMode != PacketHandleMode.None || cfg.WorldChain.Count != 3) return;
        var source = args.Server;
        int index = cfg.WorldChain.FindIndex(w => string.Equals(w, source.Name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return; // private worlds retain native items
        args.HandleMode = PacketHandleMode.Cancel;
        args.StopPropagation = true;
        var ts = TShock.Players[args.Who];
        if (ts == null || !ts.IsLoggedIn || ts.GetCurrentServer() != source) return;
        void Use()
        {
            if (manager != Current || !ReferenceEquals(ts, TShock.Players[ts.Index]) || !ts.Active ||
                ts.GetCurrentServer() != source || !ts.IsLoggedIn || !ts.HasPermission(Permissions.magicconch)) return;
            int side = Continent.OppositeOcean(index, ts.X, source.Main.maxTilesX);
            var target = side < 0 ? null : UnifiedServerCoordinator.Servers.FirstOrDefault(w =>
                w.IsRunning && string.Equals(w.Name, cfg.WorldChain[side], StringComparison.OrdinalIgnoreCase));
            if (target == null || target == source || !manager!.Travel(ts, target,
                (world, player) => Ocean(world, player.TPlayer, side == 2), null, 5))
                ts.SendInfoMessage("对岸暂时无法到达，请稍后再试。");
        }
        if (source.Dispatcher.CheckAccess()) Use();
        else source.Dispatcher.Post(Use);
    }

    private static Vector2? Ocean(ServerContext world, Player player, bool east)
    {
        if (!TeleportHelpers.RequestMagicConchTeleportPosition(world, player, east ? -1 : 1, east, out var point))
            return null;
        var pos = new Vector2(point.X * 16 + 8 - player.width / 2, point.Y * 16 + 16 - player.height);
        // Stay clear of the reachable edge so standing at the shore cannot immediately loop.
        pos.X = Math.Clamp(pos.X, 41 * 16, (world.Main.maxTilesX - 41) * 16 - player.width);
        return Safe(world, player, pos) ? pos : Nearby(world, player, pos, 16);
    }

    public static bool Safe(ServerContext world, Player player, Vector2 position) =>
        EdgeTransferManager.IsPositionClear(world, position, player.width, player.height)
        && !Collision.LavaCollision(world, position, player.width, player.height)
        && !Collision.AnyHurtingTiles(world, position, player.width, player.height);

    public static Vector2? Nearby(ServerContext world, Player player, Vector2 desired, int radius,
        Func<Vector2, bool>? inside = null)
    {
        if (!float.IsFinite(desired.X) || !float.IsFinite(desired.Y)) return null;
        radius = Math.Clamp(radius, 0, 32);
        for (int r = 0; r <= radius; r++)
        for (int x = -r; x <= r; x++)
        for (int y = -r; y <= r; y++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(y)) != r) continue;
            var pos = new Vector2(desired.X + 16 * x, MathF.Round((desired.Y + player.height) / 16) * 16 + 16 * y - player.height);
            if ((inside == null || inside(pos)) && Safe(world, player, pos) &&
                EdgeTransferManager.HasFloor(world, pos, player.width, player.height)) return pos;
        }
        return null;
    }
}
