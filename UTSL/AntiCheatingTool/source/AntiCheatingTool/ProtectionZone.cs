using TShockAPI;
using Terraria;
using UnifierTSL;
using UnifierTSL.Servers;

namespace AntiCheatingTool;

public static class ProtectionZone
{
    private static ServerContext Current(TSPlayer player)
        => player is { RealPlayer: true } ? player.GetCurrentServer() : null;

    public static bool ContainsPlayer(TSPlayer player, Config cfg)
    {
        var server = Current(player);
        if (server is null || !server.IsRunning) return false;
        var avatar = server.Main.player[player.Index];
        if (avatar == null || !ReferenceEquals(avatar, player.TPlayer)) return false;
        return ContainsTile(server, player.TileX, player.TileY, cfg.Protection);
    }

    public static bool ContainsProjectile(Projectile projectile, Config cfg)
    {
        int index = projectile.whoAmI;
        foreach (var server in UnifiedServerCoordinator.Servers)
        {
            if (!server.IsRunning || (uint)index >= (uint)server.Main.projectile.Length ||
                !ReferenceEquals(server.Main.projectile[index], projectile)) continue;
            return ContainsTile(server, (int)(projectile.position.X / 16f),
                (int)(projectile.position.Y / 16f), cfg.Protection);
        }
        return false;
    }

    internal static bool ContainsTile(ServerContext server, int x, int y, Protection protection)
        => (string.IsNullOrEmpty(protection.WorldName) || server.Name == protection.WorldName)
            && CompatWorld.ContainsTile(server.Main.spawnTileX, protection.UseSurface
                ? (int)server.Main.worldSurface : server.Main.spawnTileY, x, y, protection);

    public static string Describe(Config cfg, TSPlayer player = null)
    {
        var p = cfg.Protection;
        var server = Current(player);
        var center = server is { IsRunning: true }
            ? $"{server.Name} 出生点({server.Main.spawnTileX},{server.Main.spawnTileY})"
            : string.IsNullOrEmpty(p.WorldName) ? "各图出生点" : p.WorldName + " 出生点";
        return $"{center} 地上±{p.SpawnXRadius} 天空保护:{(p.SkyToSurface ? "是" : "否")} " +
            $"地下±{p.UndergroundXRadius} 深{p.UndergroundDepth}";
    }
}
