using LazyAPI.Enums;
using LazyAPI.Utility;
using ProgressHelper;
using Terraria;
using UnifierTSL;

namespace EdgeStitch.Core;

// ProgressBag looks up localized condition names. Keep the native per-world
// predicates intact, including for non-participants and while sync is disabled.
internal sealed class SharedUnlocks : IDisposable
{
    private readonly Dictionary<string, (IProgressMap Original, IProgressMap Wrapped)> aliases = [];

    private sealed class Condition(IProgressMap local, Func<Player, bool> shared) : IProgressMap
    {
        public bool GetStatus(Player? ply = null) =>
            local.GetStatus(ply) || (ply != null && shared(ply));
    }

    public SharedUnlocks(WorldSync sync, EdgeTransferManager manager)
    {
        var names = GameProgress.DefaultProgressNames;
        foreach (var (type, bit) in new[] {
            (ProgressType.EvilBoss, 34), (ProgressType.Brainof, 35), (ProgressType.BetsyT3, 33),
            (ProgressType.TowerSolar, 27), (ProgressType.TowerVortex, 28),
            (ProgressType.TowerNebula, 29), (ProgressType.TowerStardust, 30) })
        {
            var original = GameProgress.DefaultProgressTypes[type];
            var wrapped = new Condition(original, player =>
            {
                int slot = player.whoAmI;
                if ((uint)slot >= Main.maxPlayers) return false;
                var server = UnifiedServerCoordinator.GetClientCurrentlyServer(slot);
                return server != null && ReferenceEquals(server.Main.player[slot], player)
                    && sync.HasProgress(server, manager.Config, bit);
            });
            foreach (var (name, map) in names)
                if (ReferenceEquals(map, original)) aliases[name] = (original, wrapped);
        }
        foreach (var (name, entry) in aliases) names[name] = entry.Wrapped;
    }

    public void Dispose()
    {
        var names = GameProgress.DefaultProgressNames;
        foreach (var (name, entry) in aliases)
            if (names.TryGetValue(name, out var map) && ReferenceEquals(map, entry.Wrapped))
                names[name] = entry.Original;
    }
}