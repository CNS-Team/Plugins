using System;
using System.Globalization;
using AurCore.API;

namespace AurCore.WorldCommandChannel;

public sealed class WorldCommandChannelPlugin : IWorldCommandChannel
{
    public string Contract => "AurCore.WorldCommandChannel/1";

    public int Targets(ReadOnlySpan<RouteMap> maps, string selector)
    {
        if (maps.Length is < 1 or > 16 || string.IsNullOrWhiteSpace(selector)) return 0;
        bool all = selector.Equals("all", StringComparison.OrdinalIgnoreCase);
        bool byId = selector[0] == '#';
        int id = 0;
        if (byId && !int.TryParse(selector.AsSpan(1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out id)) return 0;
        bool byIndex = int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out int index);
        int mask = 0;
        for (int i = 0; i < maps.Length; i++)
        {
            if (!all && !(byId ? maps[i].Id == id : byIndex ? i + 1 == index :
                string.Equals(maps[i].Name, selector, StringComparison.OrdinalIgnoreCase))) continue;
            if (!all && (mask != 0 || !maps[i].Running)) return 0;
            if (maps[i].Running) mask |= 1 << i;
        }
        return mask;
    }

    public RouteAction Parse(string command)
    {
        if (string.IsNullOrEmpty(command) || command.Length > 32 || command.AsSpan().ContainsAny('\r', '\n', '\0'))
            return RouteAction.None;
        var text = command.AsSpan().Trim();
        if (text.StartsWith("/")) text = text[1..];
        if (text.Equals("status", StringComparison.OrdinalIgnoreCase)) return RouteAction.Status;
        if (text.Equals("players", StringComparison.OrdinalIgnoreCase)) return RouteAction.Players;
        if (text.Equals("spawn", StringComparison.OrdinalIgnoreCase)) return RouteAction.Spawn;
        if (text.Equals("time", StringComparison.OrdinalIgnoreCase)) return RouteAction.Time;
        if (text.Equals("time day", StringComparison.OrdinalIgnoreCase)) return RouteAction.Day;
        if (text.Equals("time noon", StringComparison.OrdinalIgnoreCase)) return RouteAction.Noon;
        if (text.Equals("time night", StringComparison.OrdinalIgnoreCase)) return RouteAction.Night;
        if (text.Equals("time midnight", StringComparison.OrdinalIgnoreCase)) return RouteAction.Midnight;
        return RouteAction.None;
    }

    public void Probe()
    {
        RouteMap[] maps = [new(4, "A", true, 600, 300), new(9, "B", true, 600, 300)];
        if (Targets(maps, "all") != 3 || Targets(maps, "#9") != 2 || Targets(maps, "1") != 1 ||
            Parse("/time midnight") != RouteAction.Midnight || Parse("unknown") != RouteAction.None)
            throw new InvalidOperationException("世界选择器或指令白名单不正确。");
    }
}
