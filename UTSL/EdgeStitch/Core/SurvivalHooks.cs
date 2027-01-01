using LazyAPI.Enums;
using LazyAPI.Utility;
using Terraria;
using Terraria.ID;
using TShockAPI;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;
using NpcHooks = On.Terraria.NPCSystemContext;

namespace EdgeStitch.Core;

// Only installed for explicit survival profiles. Other servers keep their own rules.
internal sealed class SurvivalHooks : IDisposable
{
    private const string Key = "Pigeon.EdgeStitch.BagProgress.v1";
    private const string ReportKey = "Pigeon.EdgeStitch.ProgressReport.v1";
    private readonly Func<ServerContext, (int[] Bosses, int[] Events)?> report;
    private readonly Func<int, string, bool?> lookup;
    private readonly EdgeTransferManager manager;
    private readonly WorldSync sync;
    private readonly Dictionary<string, int> bits = new(StringComparer.Ordinal);
    private readonly bool split;
    private volatile bool disposed;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<RootContext, byte> deaths = new();

    public SurvivalHooks(WorldSync sync, EdgeTransferManager manager)
    {
        this.manager = manager;
        this.sync = sync;
        manager.Sync = sync;
        split = manager.Config.Split;
        // Bag predicates are separate from the native world/biome predicates.
        ProgressType?[] flags = [
            ProgressType.EyeOfCthulhu, null, ProgressType.Skeletron, ProgressType.SlimeKing,
            ProgressType.QueenBee, ProgressType.Deerclops, ProgressType.TheDestroyer, ProgressType.TheTwins,
            ProgressType.SkeletronPrime, null, ProgressType.Plantera, ProgressType.Golem, ProgressType.DukeFishron,
            ProgressType.EmpressOfLight, ProgressType.QieenSlime, ProgressType.LunaticCultist, ProgressType.Moonlord,
            ProgressType.HalloweenKing, ProgressType.HalloweenTree, ProgressType.ChristmasIceQueen,
            ProgressType.ChristmasSantank, ProgressType.ChristmasTree, ProgressType.Martians, ProgressType.Goblins,
            ProgressType.Pirates, ProgressType.Frost, ProgressType.Clown, ProgressType.TowerSolar,
            ProgressType.TowerVortex, ProgressType.TowerNebula, ProgressType.TowerStardust, ProgressType.DrakMageT1,
            ProgressType.OrgeT2, ProgressType.BetsyT3, ProgressType.EvilBoss, ProgressType.Brainof, ProgressType.WallOfFlesh
        ];
        for (int bit = 0; bit < flags.Length; bit++)
            if (flags[bit] is { } type)
                foreach (var (name, map) in GameProgress.DefaultProgressNames)
                    if (ReferenceEquals(map, GameProgress.DefaultProgressTypes[type])) bits.Add(name, bit);
        report = sync.Report;
        AppDomain.CurrentDomain.SetData(ReportKey, report);
        lookup = Lookup;
        AppDomain.CurrentDomain.SetData(Key, lookup);
        On.Terraria.Player.Spawn += manager.ObserveSpawn;
        UnifierApi.EventHub.Coordinator.PreServerTransfer.Register(Transfer, HandlerPriority.Highest);
        UnifierApi.EventHub.Coordinator.ServerCheckPlayerCanJoinIn.Register(Join, HandlerPriority.Highest);
        if (manager.Config.RequireRpgAdmission)
            UnifierApi.EventHub.Coordinator.SwitchJoinServer.Register(SelectMiddle, HandlerPriority.Highest);
        if (!split) return;
        On.Terraria.WorldGenSystemContext.StartHardmode += Start;
        On.Terraria.NPC.DoDeathEvents += Death;
        NpcHooks.NewNPC += NewNpc;
        NpcHooks.SpawnBoss += SpawnBoss;
        NpcHooks.SpawnOnPlayer += SpawnOnPlayer;
    }

    private bool? Lookup(int slot, string key)
    {
        if (disposed || (uint)slot >= Main.maxPlayers || TShock.Players[slot] is not { Active: true, IsLoggedIn: true } p ||
            p.GetCurrentServer() is not { } w || manager.Config.Index(w.Name) < 0 || !sync.Ready(w)) return false;
        if (key.Length == 0) return true;
        return bits.TryGetValue(key, out int bit) ? sync.HasProgress(w, manager.Config, bit) : null;
    }

    private void SelectMiddle(ref ValueEventNoCancelArgs<SwitchJoinServerEvent> args)
    {
        // 只从宿主已通过原生资格检查的候选中选，绝不退到其他图。
        args.Content.JoinServer = args.Content.Servers.FirstOrDefault(s =>
            s.IsRunning && AdmissionPolicy.CanJoinInitially(manager.Config.Index(s.Name)) && !s.Main.hardMode);
        args.StopPropagation = true;
    }

    private void Join(ref ValueEventNoCancelArgs<ServerCheckPlayerCanJoinIn> args)
    {
        ref var e = ref args.Content;
        int index = manager.Config.Index(e.Server.Name);
        if (index < 0) { e.CanJoin = false; return; }
        if (!manager.Config.RequireRpgAdmission)
        {
            if (!sync.Ready(e.Server) || (WorldGen.TransformingWorld && e.Server.Main.hardMode)) e.CanJoin = false;
            return;
        }
        int who = e.Player.whoAmI;
        var player = (uint)who < Main.maxPlayers && ReferenceEquals(UnifiedServerCoordinator.globalClients[who], e.Client)
            && ReferenceEquals(UnifiedServerCoordinator.players[who], e.Player)
            && UnifiedServerCoordinator.GetClientCurrentlyServer(who) != null ? TShock.Players[who] : null;
        string? denial = player == null && !AdmissionPolicy.CanJoinInitially(index)
            ? "初次进入和重连只能选择中图。" : manager.Denial(player, e.Server);
        if (denial == null) return;
        e.CanJoin = false;
        e.FailReason = Terraria.Localization.NetworkText.FromLiteral(denial);
    }

    private void Transfer(ref ReadonlyEventArgs<PreServerTransferEvent> args)
    {
        var e = args.Content;
        if ((manager.Config.Index(e.Server.Name) < 0 || manager.Config.Index(e.Target.Name) < 0)
            && !manager.HasManagedPassage(e.Who, e.Server, e.Target))
        {
            args.Handled = args.StopPropagation = true;
            TShock.Players[e.Who]?.SendInfoMessage("附加地图请使用专用入口或返程指令。");
            return;
        }
        string? denial = manager.Denial(TShock.Players[e.Who], e.Target);
        if (denial == null) return;
        args.Handled = args.StopPropagation = true;
        if (!manager.RecordEdgeDenial(e.Who, e.Server, e.Target, denial))
            TShock.Players[e.Who]?.SendInfoMessage(denial);
    }

    private void Death(On.Terraria.NPC.orig_DoDeathEvents orig, NPC npc, RootContext root, Player player)
    {
        if (npc.type != NPCID.WallofFlesh || root is not ServerContext w || manager.Config.Index(w.Name) < 0 ||
            !deaths.TryAdd(root, 0)) { orig(npc, root, player); return; }
        try
        {
            orig(npc, root, player);
            sync.WallDefeated(w, manager.Config);
        }
        finally { deaths.TryRemove(root, out _); }
    }

    private void Start(On.Terraria.WorldGenSystemContext.orig_StartHardmode orig, WorldGenSystemContext self, bool force)
    {
        // The original death routine creates the drop box. Only defer its conversion call.
        if (self.root is ServerContext w)
        {
            int index = manager.Config.Index(w.Name);
            if (index == 1 || deaths.ContainsKey(w)) return;
            if (manager.Config.RequireRpgAdmission && index is 0 or 2 && (force || !sync.ConsumeStart(w))) return;
        }
        orig(self, force);
    }

    private bool Block(RootContext root, int npc) => root is ServerContext world &&
        new SurvivalPolicy(true).BlockBoss(manager.Config.Index(world.Name), npc);

    private int NewNpc(NpcHooks.orig_NewNPC orig, NPCSystemContext self, Terraria.DataStructures.IEntitySource source,
        int x, int y, int type, int start, float a, float b, float c, float d, int target) =>
        Block(self.root, type) ? Main.maxNPCs : orig(self, source, x, y, type, start, a, b, c, d, target);
    private void SpawnBoss(NpcHooks.orig_SpawnBoss orig, NPCSystemContext self, int x, int y, int type, int target, float a, float b, float c, float d)
    { if (!Block(self.root, type)) orig(self, x, y, type, target, a, b, c, d); }
    private void SpawnOnPlayer(NpcHooks.orig_SpawnOnPlayer orig, NPCSystemContext self, int player, int type, float a, float b, float c, float d)
    { if (!Block(self.root, type)) orig(self, player, type, a, b, c, d); }

    public void Dispose()
    {
        disposed = true;
        if (ReferenceEquals(AppDomain.CurrentDomain.GetData(ReportKey), report)) AppDomain.CurrentDomain.SetData(ReportKey, null);
        if (ReferenceEquals(AppDomain.CurrentDomain.GetData(Key), lookup)) AppDomain.CurrentDomain.SetData(Key, null);
        On.Terraria.Player.Spawn -= manager.ObserveSpawn;
        UnifierApi.EventHub.Coordinator.PreServerTransfer.UnRegister(Transfer);
        UnifierApi.EventHub.Coordinator.ServerCheckPlayerCanJoinIn.UnRegister(Join);
        if (manager.Config.RequireRpgAdmission)
            UnifierApi.EventHub.Coordinator.SwitchJoinServer.UnRegister(SelectMiddle);
        manager.Sync = null;
        if (!split) return;
        On.Terraria.WorldGenSystemContext.StartHardmode -= Start;
        On.Terraria.NPC.DoDeathEvents -= Death;
        NpcHooks.NewNPC -= NewNpc;
        NpcHooks.SpawnBoss -= SpawnBoss;
        NpcHooks.SpawnOnPlayer -= SpawnOnPlayer;
        deaths.Clear();
    }
}
