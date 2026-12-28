using Terraria;
using TShockAPI;
using TShockAPI.Hooks;
using TrProtocol.NetPackets;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;
using System.Runtime.CompilerServices;
using System.Collections.Concurrent;
using Microsoft.Xna.Framework;
using Hooks = On.Terraria.NPCSystemContext;

namespace LazyAPI;

public abstract class MaintenanceHooks : HookDispatch<MaintenanceHooks>
{
    private const string PlanKey = "Pigeon.FixTools.ProgressPlan.v1";
    protected static string? ActivePlan { get; private set; }
    protected abstract bool ManagedMode { get; }
    protected abstract bool NoticeEnabled { get; }
    protected abstract string? Plan { get; }
    private static Command? notice;
    protected static bool NoticeRegistered => notice != null;
    protected static void UpdateNotice(bool enabled)
    {
        if (enabled == (notice != null)) return;
        if (notice != null)
        {
            TShockAPI.Commands.ChatCommands.Remove(notice);
            notice = null;
        }
        else
        {
            notice = new Command(RouteNotice, "入服公告") { AllowServer = false, HelpText = "重看本服入服公告" };
            TShockAPI.Commands.ChatCommands.Add(notice);
        }
    }

    protected sealed class WorldState
    {
        public long NextPoll, NextArchive;
        public Guid Id;
        public DateTime? LastActivity, Requested;
        public DateTime PreviousWrite;
    }

    protected static readonly ConditionalWeakTable<ServerContext, WorldState> worlds = new();
    protected static readonly ConditionalWeakTable<TSPlayer, object> saved = new(), welcomed = new();
    internal static readonly ConcurrentDictionary<(RootContext, string), long> PlanNotices = new();

    private protected override void ClearState()
    {
        UpdateNotice(false);
        if (ActivePlan != null && ReferenceEquals(AppDomain.CurrentDomain.GetData(PlanKey), ActivePlan))
            AppDomain.CurrentDomain.SetData(PlanKey, null);
        ActivePlan = null;
        worlds.Clear();
        saved.Clear();
        welcomed.Clear();
        PlanNotices.Clear();
    }

    private protected sealed override void Attach()
    {
        if (!ManagedMode) return;
        ActivePlan = Plan;
        if (ActivePlan != null)
        {
            Bind(() => Hooks.NewNPC += RouteNewNpc,
                 () => Hooks.NewNPC -= RouteNewNpc);
            Bind(() => Hooks.SpawnOnPlayer += RouteSpawnPlayer,
                 () => Hooks.SpawnOnPlayer -= RouteSpawnPlayer);
            Bind(() => Hooks.SpawnBoss += RouteBoss,
                 () => Hooks.SpawnBoss -= RouteBoss);
            Bind(() => Hooks.SpawnWOF += RouteWall,
                 () => Hooks.SpawnWOF -= RouteWall);
            Bind(() => Hooks.SpawnSkeletron += RouteSkeleton,
                 () => Hooks.SpawnSkeletron -= RouteSkeleton);
            Bind(() => Hooks.SpawnMechQueen += RouteMech,
                 () => Hooks.SpawnMechQueen -= RouteMech);
            Bind(() => On.Terraria.NPC.StrikeNPC += RouteStrike,
                 () => On.Terraria.NPC.StrikeNPC -= RouteStrike);
            Register(new Command("", RouteShow, "进度锁", "pco") { HelpText = "查看生存 BOSS 解锁时间" });
            AppDomain.CurrentDomain.SetData(PlanKey, ActivePlan);
        }
        UpdateNotice(NoticeEnabled);
        Bind(() => GeneralHooks.ReloadEvent += RouteReloadMaintenance,
             () => GeneralHooks.ReloadEvent -= RouteReloadMaintenance);
        Bind(() => On.Terraria.MainSystemContext.DoUpdate_AutoSave += RouteAutoSave,
             () => On.Terraria.MainSystemContext.DoUpdate_AutoSave -= RouteAutoSave);
        Bind(() => UnifierApi.EventHub.Game.PostUpdate.Register(RouteActiveWorld, HandlerPriority.Normal),
             () => UnifierApi.EventHub.Game.PostUpdate.UnRegister(RouteActiveWorld));
        Bind(() => UnifierApi.EventHub.Game.IdleUpdate.Register(RouteIdleWorld, HandlerPriority.Normal),
             () => UnifierApi.EventHub.Game.IdleUpdate.UnRegister(RouteIdleWorld));
        Bind(() => NetPacketHandler.Register<SpawnPlayer>(RouteJoinBackup, HandlerPriority.Low),
             () => NetPacketHandler.UnRegister<SpawnPlayer>(RouteJoinBackup));
        Bind(() => UnifierApi.EventHub.Netplay.LeaveEvent.Register(RouteBackupLeave, HandlerPriority.AboveNormal),
             () => UnifierApi.EventHub.Netplay.LeaveEvent.UnRegister(RouteBackupLeave));
        Bind(() => UnifierApi.EventHub.Netplay.SocketResetEvent.Register(RouteBackupReset, HandlerPriority.AboveNormal),
             () => UnifierApi.EventHub.Netplay.SocketResetEvent.UnRegister(RouteBackupReset));
        Bind(() => On.Terraria.GameContent.CraftingRequestsSystemContext.CanCraftFromChest += RouteCraft,
             () => On.Terraria.GameContent.CraftingRequestsSystemContext.CanCraftFromChest -= RouteCraft);
        Register(new Command("pout.use", RouteBackup, "pbackup", "备份查询") { AllowServer = true, HelpText = "查询玩家退出备份" });
        Register(new Command("pout.use", RouteRestore, "prestore", "备份恢复") { AllowServer = true, HelpText = "恢复玩家 SSC" });
    }

    protected abstract int NewNpc(Hooks.orig_NewNPC orig, NPCSystemContext self, Terraria.DataStructures.IEntitySource source, int x, int y, int type, int start, float a, float b, float c, float d, int target);
    private static int RouteNewNpc(Hooks.orig_NewNPC orig, NPCSystemContext self, Terraria.DataStructures.IEntitySource source, int x, int y, int type, int start, float a, float b, float c, float d, int target)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(self, source, x, y, type, start, a, b, c, d, target);
        return lease.Handler.NewNpc(orig, self, source, x, y, type, start, a, b, c, d, target);
    }

    protected abstract void SpawnPlayer(Hooks.orig_SpawnOnPlayer orig, NPCSystemContext self, int player, int type, float a, float b, float c, float d);
    private static void RouteSpawnPlayer(Hooks.orig_SpawnOnPlayer orig, NPCSystemContext self, int player, int type, float a, float b, float c, float d)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, player, type, a, b, c, d); return; }
        lease.Handler.SpawnPlayer(orig, self, player, type, a, b, c, d);
    }

    protected abstract void Boss(Hooks.orig_SpawnBoss orig, NPCSystemContext self, int x, int y, int type, int target, float a, float b, float c, float d);
    private static void RouteBoss(Hooks.orig_SpawnBoss orig, NPCSystemContext self, int x, int y, int type, int target, float a, float b, float c, float d)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, x, y, type, target, a, b, c, d); return; }
        lease.Handler.Boss(orig, self, x, y, type, target, a, b, c, d);
    }

    protected abstract void Wall(Hooks.orig_SpawnWOF orig, NPCSystemContext self, Vector2 position);
    private static void RouteWall(Hooks.orig_SpawnWOF orig, NPCSystemContext self, Vector2 position)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, position); return; }
        lease.Handler.Wall(orig, self, position);
    }

    protected abstract void Skeleton(Hooks.orig_SpawnSkeletron orig, NPCSystemContext self, int player, bool redHat);
    private static void RouteSkeleton(Hooks.orig_SpawnSkeletron orig, NPCSystemContext self, int player, bool redHat)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self, player, redHat); return; }
        lease.Handler.Skeleton(orig, self, player, redHat);
    }

    protected abstract bool Mech(Hooks.orig_SpawnMechQueen orig, NPCSystemContext self, int player);
    private static bool RouteMech(Hooks.orig_SpawnMechQueen orig, NPCSystemContext self, int player)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(self, player);
        return lease.Handler.Mech(orig, self, player);
    }

    protected abstract int Strike(On.Terraria.NPC.orig_StrikeNPC orig, NPC npc, RootContext root, int damage, float knock, int dir, bool crit, bool noEffect, int context, Entity source);
    private static int RouteStrike(On.Terraria.NPC.orig_StrikeNPC orig, NPC npc, RootContext root, int damage, float knock, int dir, bool crit, bool noEffect, int context, Entity source)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(npc, root, damage, knock, dir, crit, noEffect, context, source);
        return lease.Handler.Strike(orig, npc, root, damage, knock, dir, crit, noEffect, context, source);
    }

    protected abstract void Show(CommandArgs args);
    private static void RouteShow(CommandArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.Show(args);
    }

    protected abstract void Notice(CommandArgs args);
    private static void RouteNotice(CommandArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.Notice(args);
    }

    protected abstract void JoinBackup(ref ReceivePacketEvent<SpawnPlayer> args);
    private static void RouteJoinBackup(ref ReceivePacketEvent<SpawnPlayer> args)
    {
        using var lease = new Lease();
        lease.Handler?.JoinBackup(ref args);
    }

    protected abstract void Backup(CommandArgs args);
    private static void RouteBackup(CommandArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.Backup(args);
    }

    protected abstract void Restore(CommandArgs args);
    private static void RouteRestore(CommandArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.Restore(args);
    }

    protected abstract void ReloadMaintenance(ReloadEventArgs args);
    private static void RouteReloadMaintenance(ReloadEventArgs args)
    {
        using var lease = new Lease();
        lease.Handler?.ReloadMaintenance(args);
    }

    protected abstract void AutoSave(On.Terraria.MainSystemContext.orig_DoUpdate_AutoSave orig, Terraria.MainSystemContext self);
    private static void RouteAutoSave(On.Terraria.MainSystemContext.orig_DoUpdate_AutoSave orig, Terraria.MainSystemContext self)
    {
        using var lease = new Lease();
        if (lease.Handler == null) { orig(self); return; }
        lease.Handler.AutoSave(orig, self);
    }

    protected abstract void ActiveWorld(ref ReadonlyNoCancelEventArgs<ServerEvent> e);
    private static void RouteActiveWorld(ref ReadonlyNoCancelEventArgs<ServerEvent> e)
    {
        using var lease = new Lease();
        lease.Handler?.ActiveWorld(ref e);
    }

    protected abstract void IdleWorld(ref ReadonlyNoCancelEventArgs<ServerEvent> e);
    private static void RouteIdleWorld(ref ReadonlyNoCancelEventArgs<ServerEvent> e)
    {
        using var lease = new Lease();
        lease.Handler?.IdleWorld(ref e);
    }

    protected abstract void BackupLeave(ref ReadonlyNoCancelEventArgs<LeaveEvent> args);
    private static void RouteBackupLeave(ref ReadonlyNoCancelEventArgs<LeaveEvent> args)
    {
        using var lease = new Lease();
        lease.Handler?.BackupLeave(ref args);
    }

    protected abstract void BackupReset(ref ReadonlyNoCancelEventArgs<SocketResetEvent> args);
    private static void RouteBackupReset(ref ReadonlyNoCancelEventArgs<SocketResetEvent> args)
    {
        using var lease = new Lease();
        lease.Handler?.BackupReset(ref args);
    }

    protected abstract bool Craft(On.Terraria.GameContent.CraftingRequestsSystemContext.orig_CanCraftFromChest orig, Terraria.GameContent.CraftingRequestsSystemContext self, Terraria.Chest chest, int whoAmI);
    private static bool RouteCraft(On.Terraria.GameContent.CraftingRequestsSystemContext.orig_CanCraftFromChest orig, Terraria.GameContent.CraftingRequestsSystemContext self, Terraria.Chest chest, int whoAmI)
    {
        using var lease = new Lease();
        if (lease.Handler == null) return orig(self, chest, whoAmI);
        return lease.Handler.Craft(orig, self, chest, whoAmI);
    }
}
