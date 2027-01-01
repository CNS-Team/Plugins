using LazyAPI.Enums;
using LazyAPI.Utility;
using Microsoft.Xna.Framework;
using PacketTypes = TrProtocol.MessageID;
using TShockAPI;

namespace LazyAPI.Extensions;
public static class TSPlayerExtension
{
    private static readonly string combatTextFormat = new string('\n', 20) + "{0}" + new string('\n', 20);
    public static void SendCombatText(this TSPlayer player, string message, Color color, bool visableToOthers = true)
    {
        if (!player.RealPlayer || player.GetCurrentServer() is not { } world) return;
        (visableToOthers ? new TSPlayerAll(world) : player).SendData(PacketTypes.CombatTextString, message, (int) color.PackedValue, player.X, player.Y);
    }
    public static void SendStatusMessage(this TSPlayer player, string message)
    {
        player.SendData(PacketTypes.StatusText, string.Format(combatTextFormat, message));
    }

    public static void SendPlayerUpdate(this TSPlayer player)
    {
        player.SendData(PacketTypes.PlayerControls, "", player.Index);
    }

    public static void SendPlayerSlot(this TSPlayer player, int slot)
    {
        player.SendData(PacketTypes.SyncEquipment, "", player.Index, slot);
    }

    public static Dictionary<string, bool> GetProgress(this TSPlayer Player)
    {
        return GameProgress.DefaultProgressNames
            .ToDictionary(p => p.Key, p => p.Value.GetStatus(Player.TPlayer));
    }

    public static bool ProgressComplete(this TSPlayer Player, IEnumerable<string> names) =>
        Player.ProgressComplete(names, null);

    // Context-specific unlocks must not modify other users of world predicates.
    public static bool ProgressComplete(this TSPlayer Player, IEnumerable<string> names, Func<int, string, bool?>? shared)
    {
        var player = Player.TPlayer;
        var world = GameProgress.ResolveWorld(player);
        foreach (var name in names)
        {
            var orParts = name.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var orResult = false;
            foreach (var part in orParts)
            {
                var trimmed = part.Trim();
                var negate = trimmed.StartsWith('!');
                var key = negate ? trimmed[1..] : trimmed;

                if (GameProgress.DefaultProgressNames.TryGetValue(key, out var pm))
                {
                    bool? value = world == null ? null : shared?.Invoke(Player.Index, key);
                    if (value.HasValue)
                        orResult |= negate ? !value.Value : value.Value;
                    else if (GameProgress.TryGetStatus(pm, world, player, out bool status))
                        orResult |= negate ? !status : status;
                }
            }
            if (!orResult)
            {
                return false;
            }
        }
        return true;
    }


    public static bool ProgressComplete(this TSPlayer Player, IEnumerable<ProgressType> progresses)
    {
        var player = Player.TPlayer;
        var world = GameProgress.ResolveWorld(player);
        return progresses.All(type => GameProgress.DefaultProgressTypes.TryGetValue(type, out var map)
            && GameProgress.TryGetStatus(map, world, player, out bool status) && status);
    }
}
