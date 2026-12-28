using LazyAPI.Attributes;
using LazyAPI.Enums;
using ProgressHelper;
using System.Linq.Expressions;
using System.Reflection;
using Terraria;
using Terraria.GameContent.Bestiary;
using Terraria.ID;
using UnifierTSL;
using UnifierTSL.Servers;

namespace LazyAPI.Utility;

public class GameProgress
{
    public static Dictionary<string, IProgressMap> DefaultProgressNames { get; } = new();
    public static Dictionary<ProgressType, IProgressMap> DefaultProgressTypes { get; } = new();

    static GameProgress()
    {
        // Compile once per enum member. Aliases share the same predicate, never a captured world.
        foreach (var type in Enum.GetValues<ProgressType>())
        {
            var field = typeof(ProgressType).GetField(type.ToString())!;
            var map = new Map(type, field.GetCustomAttribute<ProgressMapAttribute>()!);
            DefaultProgressTypes.Add(type, map);
            foreach (var name in field.GetCustomAttribute<ProgressNameAttribute>()!.Names)
                DefaultProgressNames.Add(name, map);
        }
    }

    internal static ServerContext? ResolveWorld(Player? player)
    {
        if (player != null)
        {
            int slot = player.whoAmI;
            if ((uint)slot >= Main.maxPlayers) return null;
            var world = UnifiedServerCoordinator.GetClientCurrentlyServer(slot);
            return world != null && ReferenceEquals(world.Main.player[slot], player) ? world : null;
        }

        var worlds = UnifiedServerCoordinator.Servers;
        return worlds.Length == 1 ? worlds[0] : null;
    }

    public static bool InBestiaryDB(int ID) => ResolveWorld(null) is { } world && InBestiaryDB(world, ID);

    public static bool InBestiaryDB(ServerContext world, int id) =>
        world.Main.BestiaryDB?.FindEntryByNPCID(id)?.UIInfoProvider?.GetEntryUICollectionInfo(world).UnlockState
        == BestiaryEntryUnlockState.CanShowDropsWithDropRates_4;

    public static bool GetStatus(ServerContext world, ProgressType type, Player? player = null) =>
        DefaultProgressTypes.TryGetValue(type, out var map) &&
        TryGetStatus(map, world, player, out bool status) && status;

    internal static bool TryGetStatus(IProgressMap map, ServerContext? world, Player? player, out bool status)
    {
        status = false;
        if (map is Map native)
            return native.TryRead(world, player, out status);
        if (world is null) return false;
        status = map.GetStatus(player);
        return true;
    }

    private sealed class Map : IProgressMap
    {
        private readonly ProgressType type;
        private readonly bool needsPlayer;
        private readonly Func<ServerContext, Player?, bool> predicate;

        internal Map(ProgressType type, ProgressMapAttribute mapping)
        {
            this.type = type;
            needsPlayer = mapping.Target == typeof(Player);
            predicate = type switch
            {
                ProgressType.ShoppingZone_Forest => (world, player) => player!.GetShoppingZone_Forest(world),
                ProgressType.NoLimit => (_, _) => true,
                ProgressType.EvilBoss => (world, _) => InBestiaryDB(world, NPCID.EaterofWorldsHead),
                ProgressType.Brainof => (world, _) => InBestiaryDB(world, NPCID.BrainofCthulhu),
                _ => Compile(mapping)
            };
        }

        private static Func<ServerContext, Player?, bool> Compile(ProgressMapAttribute mapping)
        {
            var world = Expression.Parameter(typeof(ServerContext));
            var player = Expression.Parameter(typeof(Player));
            Expression target = mapping.Target == typeof(Player) ? player : Expression.Field(world, mapping.Target.Name);
            var field = Expression.PropertyOrField(target, mapping.Filed);
            var expected = Expression.Convert(Expression.Constant(mapping.Value), field.Type);
            return Expression.Lambda<Func<ServerContext, Player?, bool>>(
                Expression.Equal(field, expected), world, player).Compile();
        }

        public bool GetStatus(Player? ply = null) => TryRead(ResolveWorld(ply), ply, out bool result) && result;

        internal bool TryRead(ServerContext? world, Player? player, out bool result)
        {
            result = type == ProgressType.NoLimit;
            if (result) return true;
            if (world == null || (needsPlayer && player == null)) return false;
            if (player != null && ((uint)player.whoAmI >= Main.maxPlayers ||
                !ReferenceEquals(world.Main.player[player.whoAmI], player))) return false;
            result = predicate(world, player);
            return true;
        }
    }
}
