using Terraria;
using TShockAPI;
using TShockAPI.Hooks;
using TrProtocol.NetPackets;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;
using TrProtocol;
using TrProtocol.NetPackets.Modules;
using Microsoft.Xna.Framework;
using MonoMod.RuntimeDetour;
using Terraria.GameContent.Events;

namespace LazyAPI;

public abstract class CityHooks : HookDispatch<CityHooks>
{
    protected delegate void TransferPlayer(byte slot, ServerContext destination, bool ignoreChecks);
    private protected sealed override void Attach()
    {
        Bind(() => On.Terraria.NetplaySystemContext.StartServer += RouteStartServer,
             () => On.Terraria.NetplaySystemContext.StartServer -= RouteStartServer);
        Bind(() => On.Terraria.MainSystemContext.UpdateTime += RouteUpdateTime,
             () => On.Terraria.MainSystemContext.UpdateTime -= RouteUpdateTime);
        Bind(() => On.Terraria.NPCSystemContext.SpawnNPC += RouteNaturalSpawn,
             () => On.Terraria.NPCSystemContext.SpawnNPC -= RouteNaturalSpawn);
        Bind(() => On.Terraria.MainSystemContext.StartInvasion += RouteStartInvasion,
             () => On.Terraria.MainSystemContext.StartInvasion -= RouteStartInvasion);
        Bind(() => On.Terraria.MainSystemContext.StartRain += RouteStartRain,
             () => On.Terraria.MainSystemContext.StartRain -= RouteStartRain);
        Bind(() => On.Terraria.MainSystemContext.StartSlimeRain += RouteStartSlimeRain,
             () => On.Terraria.MainSystemContext.StartSlimeRain -= RouteStartSlimeRain);
        Bind(() => On.Terraria.GameContent.Events.SandstormSystemContext.StartSandstorm += RouteStartSandstorm,
             () => On.Terraria.GameContent.Events.SandstormSystemContext.StartSandstorm -= RouteStartSandstorm);
        Bind(() => On.Terraria.WorldGenSystemContext.dropMeteor += RouteDropMeteor,
             () => On.Terraria.WorldGenSystemContext.dropMeteor -= RouteDropMeteor);
        Bind(() => On.Terraria.WorldGenSystemContext.StartMeteorShower += RouteStartMeteorShower,
             () => On.Terraria.WorldGenSystemContext.StartMeteorShower -= RouteStartMeteorShower);
        Bind(() => On.Terraria.GameContent.Events.CultistRitualSystemContext.UpdateTime += RouteUpdateCultistRitual,
             () => On.Terraria.GameContent.Events.CultistRitualSystemContext.UpdateTime -= RouteUpdateCultistRitual);
        Bind(() => On.Terraria.Projectile.ExplodeTiles += RouteExplodeTiles,
             () => On.Terraria.Projectile.ExplodeTiles -= RouteExplodeTiles);
        Bind(() => On.Terraria.Projectile.ExplodeCrackedTiles += RouteExplodeCrackedTiles,
             () => On.Terraria.Projectile.ExplodeCrackedTiles -= RouteExplodeCrackedTiles);
        Bind(() => On.Terraria.Projectile.Kill_DirtAndFluidProjectiles_RunDelegateMethodPushUpForHalfBricks += RouteSpreadMaterial,
             () => On.Terraria.Projectile.Kill_DirtAndFluidProjectiles_RunDelegateMethodPushUpForHalfBricks -= RouteSpreadMaterial);
        Bind(() => NetPacketHandler.Register<ChangeDoor>(RouteValidateDoor, HandlerPriority.BelowNormal),
             () => NetPacketHandler.UnRegister<ChangeDoor>(RouteValidateDoor));
        Bind(() => NetPacketHandler.Register<NetCreativePowersModule>(RouteRejectCitySpawnRate, HandlerPriority.Higher),
             () => NetPacketHandler.UnRegister<NetCreativePowersModule>(RouteRejectCitySpawnRate));
        Restrict<RequestReadSign>();
        Restrict<ReadSign>();
        Restrict<HitSwitch>();
        Restrict<RequestChestOpen>();
        Restrict<QuickStackChests>();
        var method = typeof(UnifiedServerCoordinator).GetMethod(nameof(UnifiedServerCoordinator.TransferPlayerToServer),
            [typeof(byte), typeof(ServerContext), typeof(bool)])
            ?? throw new MissingMethodException(nameof(UnifiedServerCoordinator.TransferPlayerToServer));
        var hook = new Hook(method, RouteQuietCityTransfer);
        Keep(hook.Dispose);
        Register(new Command(Permissions.worldsave, RouteSaveFromCommand, "citysave")
            { HelpText = "Write the current city map to its official world file." });
    }

    private static void Restrict<T>() where T : struct, INetPacket =>
        Bind(() => NetPacketHandler.Register<T>(RouteInteraction, HandlerPriority.Higher),
             () => NetPacketHandler.UnRegister<T>(RouteInteraction));

    protected abstract void CheckInteraction<T>(ref ReceivePacketEvent<T> args) where T : struct, INetPacket;
    private static void RouteInteraction<T>(ref ReceivePacketEvent<T> args) where T : struct, INetPacket
    {
        using var lease = new Lease();
        lease.Handler?.CheckInteraction(ref args);
    }

    protected abstract void StartServer(On.Terraria.NetplaySystemContext.orig_StartServer orig, NetplaySystemContext self);
    private static void RouteStartServer(On.Terraria.NetplaySystemContext.orig_StartServer orig, NetplaySystemContext self)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self); return; }
        lease.Handler.StartServer(orig, self);
    }

    protected abstract void UpdateTime(On.Terraria.MainSystemContext.orig_UpdateTime orig, MainSystemContext self);
    private static void RouteUpdateTime(On.Terraria.MainSystemContext.orig_UpdateTime orig, MainSystemContext self)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self); return; }
        lease.Handler.UpdateTime(orig, self);
    }

    protected abstract void NaturalSpawn(On.Terraria.NPCSystemContext.orig_SpawnNPC orig, NPCSystemContext self);
    private static void RouteNaturalSpawn(On.Terraria.NPCSystemContext.orig_SpawnNPC orig, NPCSystemContext self)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self); return; }
        lease.Handler.NaturalSpawn(orig, self);
    }

    protected abstract void StartInvasion(On.Terraria.MainSystemContext.orig_StartInvasion orig, MainSystemContext self, int type);
    private static void RouteStartInvasion(On.Terraria.MainSystemContext.orig_StartInvasion orig, MainSystemContext self, int type)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, type); return; }
        lease.Handler.StartInvasion(orig, self, type);
    }

    protected abstract void StartRain(On.Terraria.MainSystemContext.orig_StartRain orig, MainSystemContext self, bool instant, float? strengthOverride, bool guaranteeCoinRain);
    private static void RouteStartRain(On.Terraria.MainSystemContext.orig_StartRain orig, MainSystemContext self, bool instant, float? strengthOverride, bool guaranteeCoinRain)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, instant, strengthOverride, guaranteeCoinRain); return; }
        lease.Handler.StartRain(orig, self, instant, strengthOverride, guaranteeCoinRain);
    }

    protected abstract void StartSlimeRain(On.Terraria.MainSystemContext.orig_StartSlimeRain orig, MainSystemContext self, bool announce);
    private static void RouteStartSlimeRain(On.Terraria.MainSystemContext.orig_StartSlimeRain orig, MainSystemContext self, bool announce)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, announce); return; }
        lease.Handler.StartSlimeRain(orig, self, announce);
    }

    protected abstract void StartSandstorm(On.Terraria.GameContent.Events.SandstormSystemContext.orig_StartSandstorm orig, SandstormSystemContext self);
    private static void RouteStartSandstorm(On.Terraria.GameContent.Events.SandstormSystemContext.orig_StartSandstorm orig, SandstormSystemContext self)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self); return; }
        lease.Handler.StartSandstorm(orig, self);
    }

    protected abstract bool DropMeteor(On.Terraria.WorldGenSystemContext.orig_dropMeteor orig, WorldGenSystemContext self, bool underground);
    private static bool RouteDropMeteor(On.Terraria.WorldGenSystemContext.orig_dropMeteor orig, WorldGenSystemContext self, bool underground)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(self, underground);
        return lease.Handler.DropMeteor(orig, self, underground);
    }

    protected abstract void StartMeteorShower(On.Terraria.WorldGenSystemContext.orig_StartMeteorShower orig, WorldGenSystemContext self);
    private static void RouteStartMeteorShower(On.Terraria.WorldGenSystemContext.orig_StartMeteorShower orig, WorldGenSystemContext self)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self); return; }
        lease.Handler.StartMeteorShower(orig, self);
    }

    protected abstract void UpdateCultistRitual(On.Terraria.GameContent.Events.CultistRitualSystemContext.orig_UpdateTime orig, CultistRitualSystemContext self);
    private static void RouteUpdateCultistRitual(On.Terraria.GameContent.Events.CultistRitualSystemContext.orig_UpdateTime orig, CultistRitualSystemContext self)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self); return; }
        lease.Handler.UpdateCultistRitual(orig, self);
    }

    protected abstract void ExplodeTiles(On.Terraria.Projectile.orig_ExplodeTiles orig, Projectile self, RootContext root, Vector2 center, int radius, int minX, int maxX, int minY, int maxY, bool walls, bool hardmodeOres);
    private static void RouteExplodeTiles(On.Terraria.Projectile.orig_ExplodeTiles orig, Projectile self, RootContext root, Vector2 center, int radius, int minX, int maxX, int minY, int maxY, bool walls, bool hardmodeOres)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, root, center, radius, minX, maxX, minY, maxY, walls, hardmodeOres); return; }
        lease.Handler.ExplodeTiles(orig, self, root, center, radius, minX, maxX, minY, maxY, walls, hardmodeOres);
    }

    protected abstract void ExplodeCrackedTiles(On.Terraria.Projectile.orig_ExplodeCrackedTiles orig, Projectile self, RootContext root, Vector2 center, int radius, int minX, int maxX, int minY, int maxY);
    private static void RouteExplodeCrackedTiles(On.Terraria.Projectile.orig_ExplodeCrackedTiles orig, Projectile self, RootContext root, Vector2 center, int radius, int minX, int maxX, int minY, int maxY)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, root, center, radius, minX, maxX, minY, maxY); return; }
        lease.Handler.ExplodeCrackedTiles(orig, self, root, center, radius, minX, maxX, minY, maxY);
    }

    protected abstract void SpreadMaterial( On.Terraria.Projectile.orig_Kill_DirtAndFluidProjectiles_RunDelegateMethodPushUpForHalfBricks orig, Projectile self, RootContext root, Point point, float size, Terraria.Utils.TileActionAttempt plot);
    private static void RouteSpreadMaterial( On.Terraria.Projectile.orig_Kill_DirtAndFluidProjectiles_RunDelegateMethodPushUpForHalfBricks orig, Projectile self, RootContext root, Point point, float size, Terraria.Utils.TileActionAttempt plot)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, root, point, size, plot); return; }
        lease.Handler.SpreadMaterial(orig, self, root, point, size, plot);
    }

    protected abstract void SaveFromCommand(CommandArgs args);
    private static void RouteSaveFromCommand(CommandArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.SaveFromCommand(args);
    }

    protected abstract void QuietCityTransfer(TransferPlayer original, byte slot, ServerContext destination, bool ignoreChecks);
    private static void RouteQuietCityTransfer(TransferPlayer original, byte slot, ServerContext destination, bool ignoreChecks)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { original(slot, destination, ignoreChecks); return; }
        lease.Handler.QuietCityTransfer(original, slot, destination, ignoreChecks);
    }

    protected abstract void ValidateDoor(ref ReceivePacketEvent<ChangeDoor> args);
    private static void RouteValidateDoor(ref ReceivePacketEvent<ChangeDoor> args)
    {
        using var lease = new Lease();
        lease.Handler?.ValidateDoor(ref args);
    }

    protected abstract void RejectCitySpawnRate(ref ReceivePacketEvent<NetCreativePowersModule> args);
    private static void RouteRejectCitySpawnRate(ref ReceivePacketEvent<NetCreativePowersModule> args)
    {
        using var lease = new Lease();
        lease.Handler?.RejectCitySpawnRate(ref args);
    }
}
