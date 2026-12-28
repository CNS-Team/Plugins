using Terraria;
using TShockAPI;
using TShockAPI.Hooks;
using TrProtocol.NetPackets;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;
using Microsoft.Xna.Framework;
using AntiCheatingTool;
using ProjectileHooks = On.Terraria.Projectile;
using WorldHooks = On.Terraria.WorldGenSystemContext;
using NpcHooks = On.Terraria.NPCSystemContext;

namespace LazyAPI;

public abstract class AntiCheatHooks : HookDispatch<AntiCheatHooks>
{
    internal static ViolationTracker Summons = new(), Flood = new();
    internal static Dictionary<(int, string, string), long> Notices = new();
    internal static ZoneTipState[] Tips = Enumerable.Range(0, 256).Select(_ => new ZoneTipState()).ToArray();
    internal static bool[] Initialized = new bool[256];
    private protected override void ClearState()
    {
        Summons = new();
        Flood = new();
        Notices = new();
        Tips = Enumerable.Range(0, 256).Select(_ => new ZoneTipState()).ToArray();
        Initialized = new bool[256];
    }
    private protected sealed override void Attach()
    {
        Bind(() => PlayerHooks.PlayerPostLogin += RouteLogin,
             () => PlayerHooks.PlayerPostLogin -= RouteLogin);
        Bind(() => PlayerHooks.PlayerLogout += RouteLogout,
             () => PlayerHooks.PlayerLogout -= RouteLogout);
        Bind(() => NetPacketHandler.ProcessPacketEvent.Register(RouteRaw, HandlerPriority.Highest),
             () => NetPacketHandler.ProcessPacketEvent.UnRegister(RouteRaw));
        Bind(() => ProjectileHooks.ExplodeTiles += RouteExplosion,
             () => ProjectileHooks.ExplodeTiles -= RouteExplosion);
        Bind(() => ProjectileHooks.Kill_ExplodeTiles += RouteOnBlast,
             () => ProjectileHooks.Kill_ExplodeTiles -= RouteOnBlast);
        Bind(() => ProjectileHooks.Kill_Bombs_DoUsualKillCode += RouteBomb,
             () => ProjectileHooks.Kill_Bombs_DoUsualKillCode -= RouteBomb);
        Bind(() => ProjectileHooks.CanExplodeTile += RouteCanExplode,
             () => ProjectileHooks.CanExplodeTile -= RouteCanExplode);
        Bind(() => WorldHooks.KillTile += RouteKillTile,
             () => WorldHooks.KillTile -= RouteKillTile);
        Bind(() => WorldHooks.KillWall += RouteKillWall,
             () => WorldHooks.KillWall -= RouteKillWall);
        Bind(() => WorldHooks.PlaceTile += RoutePlaceTile,
             () => WorldHooks.PlaceTile -= RoutePlaceTile);
        Bind(() => On.Terraria.NPC.StrikeNPC += RouteStrike,
             () => On.Terraria.NPC.StrikeNPC -= RouteStrike);
        Bind(() => NpcHooks.SpawnSkeletron += RouteSkeletron,
             () => NpcHooks.SpawnSkeletron -= RouteSkeletron);
        Bind(() => NpcHooks.SpawnMechQueen += RouteMech,
             () => NpcHooks.SpawnMechQueen -= RouteMech);
        Register(new Command("ac.admin", RouteOnAcCommand, "ac", "anticheat")
        {
            HelpText = "AntiCheatingTool 管理指令",
            HelpDesc = new string[7] { "/ac status —— 看三项开关 + 保护区参数", "/ac reload —— 重载配置（中文配置文件改完不用重启）", "/ac toggle nosummon|antiflood|multichest —— 开关对应功能", "/ac zone test —— 看自己是否在保护区内", "/ac zone radius <格> —— 热改地上和地下半径", "/ac zone depth <格> —— 热改地下深度", "/ac zone sky on|off —— 热改「出生点上空是否全保护」" }
        });
    }

    protected abstract void Explosion(ProjectileHooks.orig_ExplodeTiles orig, Projectile p, RootContext root, Vector2 center, int radius, int minX, int maxX, int minY, int maxY, bool wall, bool hardmodeOres);
    private static void RouteExplosion(ProjectileHooks.orig_ExplodeTiles orig, Projectile p, RootContext root, Vector2 center, int radius, int minX, int maxX, int minY, int maxY, bool wall, bool hardmodeOres)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(p, root, center, radius, minX, maxX, minY, maxY, wall, hardmodeOres); return; }
        lease.Handler.Explosion(orig, p, root, center, radius, minX, maxX, minY, maxY, wall, hardmodeOres);
    }

    protected abstract void OnBlast(ProjectileHooks.orig_Kill_ExplodeTiles orig, Projectile p, RootContext root);
    private static void RouteOnBlast(ProjectileHooks.orig_Kill_ExplodeTiles orig, Projectile p, RootContext root)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(p, root); return; }
        lease.Handler.OnBlast(orig, p, root);
    }

    protected abstract void Bomb(ProjectileHooks.orig_Kill_Bombs_DoUsualKillCode orig, Projectile p, RootContext root);
    private static void RouteBomb(ProjectileHooks.orig_Kill_Bombs_DoUsualKillCode orig, Projectile p, RootContext root)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(p, root); return; }
        lease.Handler.Bomb(orig, p, root);
    }

    protected abstract bool CanExplode(ProjectileHooks.orig_CanExplodeTile orig, Projectile p, RootContext root, int x, int y, bool hardmodeOres);
    private static bool RouteCanExplode(ProjectileHooks.orig_CanExplodeTile orig, Projectile p, RootContext root, int x, int y, bool hardmodeOres)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(p, root, x, y, hardmodeOres);
        return lease.Handler.CanExplode(orig, p, root, x, y, hardmodeOres);
    }

    protected abstract void KillTile(WorldHooks.orig_KillTile orig, WorldGenSystemContext w, int x, int y, bool fail, bool effect, bool noItem);
    private static void RouteKillTile(WorldHooks.orig_KillTile orig, WorldGenSystemContext w, int x, int y, bool fail, bool effect, bool noItem)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(w, x, y, fail, effect, noItem); return; }
        lease.Handler.KillTile(orig, w, x, y, fail, effect, noItem);
    }

    protected abstract void KillWall(WorldHooks.orig_KillWall orig, WorldGenSystemContext w, int x, int y, bool fail);
    private static void RouteKillWall(WorldHooks.orig_KillWall orig, WorldGenSystemContext w, int x, int y, bool fail)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(w, x, y, fail); return; }
        lease.Handler.KillWall(orig, w, x, y, fail);
    }

    protected abstract bool PlaceTile(WorldHooks.orig_PlaceTile orig, WorldGenSystemContext w, int x, int y, int type, bool mute, bool forced, int player, int style);
    private static bool RoutePlaceTile(WorldHooks.orig_PlaceTile orig, WorldGenSystemContext w, int x, int y, int type, bool mute, bool forced, int player, int style)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(w, x, y, type, mute, forced, player, style);
        return lease.Handler.PlaceTile(orig, w, x, y, type, mute, forced, player, style);
    }

    protected abstract int Strike(On.Terraria.NPC.orig_StrikeNPC orig, NPC npc, RootContext root, int damage, float knock, int dir, bool crit, bool noEffect, int context, Entity source);
    private static int RouteStrike(On.Terraria.NPC.orig_StrikeNPC orig, NPC npc, RootContext root, int damage, float knock, int dir, bool crit, bool noEffect, int context, Entity source)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(npc, root, damage, knock, dir, crit, noEffect, context, source);
        return lease.Handler.Strike(orig, npc, root, damage, knock, dir, crit, noEffect, context, source);
    }

    protected abstract void Skeletron(NpcHooks.orig_SpawnSkeletron orig, NPCSystemContext ctx, int player, bool redHat);
    private static void RouteSkeletron(NpcHooks.orig_SpawnSkeletron orig, NPCSystemContext ctx, int player, bool redHat)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(ctx, player, redHat); return; }
        lease.Handler.Skeletron(orig, ctx, player, redHat);
    }

    protected abstract bool Mech(NpcHooks.orig_SpawnMechQueen orig, NPCSystemContext ctx, int player);
    private static bool RouteMech(NpcHooks.orig_SpawnMechQueen orig, NPCSystemContext ctx, int player)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(ctx, player);
        return lease.Handler.Mech(orig, ctx, player);
    }

    protected abstract void OnAcCommand(CommandArgs args);
    private static void RouteOnAcCommand(CommandArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.OnAcCommand(args);
    }

    protected abstract void Login(PlayerPostLoginEventArgs args);
    private static void RouteLogin(PlayerPostLoginEventArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.Login(args);
    }

    protected abstract void Logout(PlayerLogoutEventArgs args);
    private static void RouteLogout(PlayerLogoutEventArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.Logout(args);
    }

    protected abstract void Raw(ref ReadonlyEventArgs<ProcessPacketEvent> args);
    private static void RouteRaw(ref ReadonlyEventArgs<ProcessPacketEvent> args)
    {
        using var lease = new Lease();
        lease.Handler?.Raw(ref args);
    }
}
