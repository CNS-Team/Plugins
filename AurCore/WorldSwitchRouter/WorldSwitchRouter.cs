using System;
using System.Globalization;
using AurCore.API;

namespace AurCore.WorldSwitchRouter;

public sealed class WorldSwitchRouterPlugin : IWorldSwitchRouter
{
    public string Contract => "AurCore.WorldSwitchRouter/1";

    public int Initial(ReadOnlySpan<RouteMap> maps, string preferred)
    {
        if (maps.IsEmpty) return -1;
        if (string.IsNullOrWhiteSpace(preferred)) return maps[0].Running ? 0 : -1;
        int index = Named(maps, preferred);
        if (index == -1 && int.TryParse(preferred, NumberStyles.None, CultureInfo.InvariantCulture, out int ordinal))
            index = ordinal - 1;
        return (uint)index < maps.Length && maps[index].Running ? index : -1;
    }

    public RouteSelection Select(ReadOnlySpan<RouteMap> maps, ReadOnlySpan<string> chain, string root, string argument)
    {
        bool home = root is "主城" or "家" || string.Equals(root, "return", StringComparison.OrdinalIgnoreCase);
        int side = home ? 1 : Side(root);
        if (side >= 0)
        {
            if (!string.IsNullOrWhiteSpace(argument)) return new(RouteCommand.ShortcutUsage);
        }
        else
        {
            if (!string.Equals(root, "go", StringComparison.OrdinalIgnoreCase)) return default;
            if (string.IsNullOrWhiteSpace(argument)) return new(RouteCommand.Usage);
            argument = argument.Trim();
            side = Side(argument);
        }
        int index = side < 0 ? Named(maps, argument) : Direction(maps, chain, side);
        return (uint)index < maps.Length && maps[index].Running
            ? new(home ? RouteCommand.Home : RouteCommand.Go, index) : new(RouteCommand.Unavailable);
    }

    private static int Side(string token) => token switch
    {
        "1" or "西" => 0, "2" or "中" => 1, "3" or "东" => 2, _ => -1
    };

    private static int Named(ReadOnlySpan<RouteMap> maps, string name)
    {
        int found = -1;
        for (int i = 0; i < maps.Length; i++)
            if (string.Equals(maps[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                if (found >= 0) return -2;
                found = i;
            }
        return found;
    }

    private static int Direction(ReadOnlySpan<RouteMap> maps, ReadOnlySpan<string> chain, int slot)
    {
        if (!chain.IsEmpty)
        {
            if (chain.Length != 3) return -1;
            Span<int> indices = stackalloc int[3];
            for (int i = 0; i < indices.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(chain[i])) return -1;
                int index = Named(maps, chain[i]);
                if (index < 0 || indices[..i].Contains(index)) return -1;
                indices[i] = index;
            }
            return indices[slot];
        }
        if (maps.Length == 1) return slot == 1 ? 0 : -1;
        if (maps.Length < 3) return -1;
        int west = -1, east = -1;
        for (int i = 0; i < maps.Length; i++)
        {
            string name = maps[i].Name;
            if (string.IsNullOrWhiteSpace(name)) return -1;
            if (name.EndsWith("·西", StringComparison.Ordinal))
            {
                if (west >= 0) return -1;
                west = i;
            }
            if (name.EndsWith("·东", StringComparison.Ordinal))
            {
                if (east >= 0) return -1;
                east = i;
            }
        }
        if (west < 0 && east < 0) return maps.Length == 3 ? slot : -1;
        if (west < 0 || east < 0) return -1;
        string stem = maps[west].Name[..^2];
        if (stem.Length == 0 || maps[east].Name != stem + "·东") return -1;
        int middle = Named(maps, stem);
        return middle < 0 ? -1 : slot == 0 ? west : slot == 1 ? middle : east;
    }

    public bool CanResume(long elapsedMilliseconds, int delayMilliseconds, int lifetimeSeconds, bool departed, bool newSession)
        => departed && newSession && elapsedMilliseconds >= Math.Max(300, delayMilliseconds) &&
           elapsedMilliseconds < Math.Max(5L, lifetimeSeconds) * 1000;

    public void Probe()
    {
        RouteMap[] maps = [new(1, "B", true, 600, 300), new(2, "A", true, 600, 300), new(3, "C", true, 600, 300)];
        if (Select(maps, ["A", "B", "C"], "go", "西") != new RouteSelection(RouteCommand.Go, 1) ||
            Initial(maps, "B") != 0 || CanResume(5000, 300, 5, true, true))
            throw new InvalidOperationException("世界顺序或重连有效期不正确。");
    }
}
