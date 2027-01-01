using Microsoft.Xna.Framework;
using Terraria;
using TShockAPI;
using UnifiedServerProcess;
using UnifierTSL.Servers;
using ProjectileHooks = On.Terraria.Projectile;
using WorldHooks = On.Terraria.WorldGenSystemContext;
using NpcHooks = On.Terraria.NPCSystemContext;

namespace AntiCheatingTool;

public partial class AntiCheatingToolPlugin
{
    // OTAPI executes blast callbacks synchronously on each world's update thread.
    // Guard only edits from that blast. Combat, drops and normal mining keep their original path.
    [ThreadStatic] private static ServerContext blast;
    private readonly Dictionary<(int, string, string), long> _lastNotice = Notices;

    private void Notice(ServerContext world, int slot, string action)
    {
        var key = (slot, world.Name, action);
        long now = Environment.TickCount64;
        lock (_lastNotice)
        {
            if (_lastNotice.TryGetValue(key, out long last) && now - last < 10000) return;
            _lastNotice[key] = now;
        }
        LogInfo($"保护拦截 {world.Name} 玩家槽 {slot} {action}");
    }

    private bool InZone(ServerContext world, int x, int y) =>
        world != null && _config.Features.EnableNoSummon && ProtectionZone.ContainsTile(world, x, y, _config.Protection);

    private bool Protected(ServerContext world, int x, int y)
    {
        if (world == null || !_config.BombHandling.Enabled) return false;
        if (ProtectionZone.ContainsTile(world, x, y, _config.Protection)) return true;
        var zone = _config.Protection;
        if (string.IsNullOrEmpty(zone.BuildingRegion) || world.Name != zone.WorldName) return false;
        var building = TShock.Regions.GetRegionByName(zone.BuildingRegion, world.Main.worldID.ToString());
        return building != null && building.InArea(x, y);
    }

    protected override void Explosion(ProjectileHooks.orig_ExplodeTiles orig, Projectile p, RootContext root, Vector2 center,
        int radius, int minX, int maxX, int minY, int maxY, bool wall, bool hardmodeOres)
    {
        var previous = blast;
        blast = root as ServerContext;
        try { orig(p, root, center, radius, minX, maxX, minY, maxY, wall, hardmodeOres); }
        finally { blast = previous; }
    }

    protected override void OnBlast(ProjectileHooks.orig_Kill_ExplodeTiles orig, Projectile p, RootContext root)
    {
        var previous = blast;
        blast = root as ServerContext;
        try { orig(p, root); }
        finally { blast = previous; }
    }

    protected override void Bomb(ProjectileHooks.orig_Kill_Bombs_DoUsualKillCode orig, Projectile p, RootContext root)
    {
        var previous = blast;
        blast = root as ServerContext;
        try { orig(p, root); }
        finally { blast = previous; }
    }

    protected override bool CanExplode(ProjectileHooks.orig_CanExplodeTile orig, Projectile p, RootContext root, int x, int y, bool hardmodeOres)
    {
        if (root is ServerContext world && Protected(world, x, y))
        {
            Notice(world, p.owner, "地表防爆");
            return false;
        }
        return orig(p, root, x, y, hardmodeOres);
    }

    private bool BlockEdit(WorldGenSystemContext world, int x, int y) =>
        blast != null && ReferenceEquals(world.root, blast) && Protected(blast, x, y);

    protected override void KillTile(WorldHooks.orig_KillTile orig, WorldGenSystemContext w, int x, int y, bool fail, bool effect, bool noItem)
    {
        if (!BlockEdit(w, x, y)) orig(w, x, y, fail, effect, noItem);
    }

    protected override void KillWall(WorldHooks.orig_KillWall orig, WorldGenSystemContext w, int x, int y, bool fail)
    {
        if (!BlockEdit(w, x, y)) orig(w, x, y, fail);
    }

    protected override bool PlaceTile(WorldHooks.orig_PlaceTile orig, WorldGenSystemContext w, int x, int y, int type,
        bool mute, bool forced, int player, int style) =>
        !BlockEdit(w, x, y) && orig(w, x, y, type, mute, forced, player, style);

    protected override int Strike(On.Terraria.NPC.orig_StrikeNPC orig, NPC npc, RootContext root, int damage, float knock,
        int dir, bool crit, bool noEffect, int context, Entity source)
    {
        if (_npcSet.Contains(npc.netID) && root is ServerContext world &&
            InZone(world, (int)npc.Center.X / 16, (int)npc.Center.Y / 16) &&
            (source is Player || source is Projectile { owner: >= 0 and < 255 }))
        {
            Notice(world, source is Player actor ? actor.whoAmI : ((Projectile)source).owner, "召唤触发物");
            return 0;
        }
        return orig(npc, root, damage, knock, dir, crit, noEffect, context, source);
    }

    private bool BlockPlayer(RootContext root, int slot)
    {
        if (root is not ServerContext world || (uint)slot >= (uint)world.Main.player.Length) return false;
        var p = world.Main.player[slot];
        if (p == null || !p.active || !InZone(world, (int)p.position.X / 16, (int)p.position.Y / 16)) return false;
        Notice(world, slot, "手动召唤");
        return true;
    }

    protected override void Skeletron(NpcHooks.orig_SpawnSkeletron orig, NPCSystemContext ctx, int player, bool redHat)
    {
        if (!BlockPlayer(ctx.root, player)) orig(ctx, player, redHat);
    }

    protected override bool Mech(NpcHooks.orig_SpawnMechQueen orig, NPCSystemContext ctx, int player) =>
        !BlockPlayer(ctx.root, player) && orig(ctx, player);
}
