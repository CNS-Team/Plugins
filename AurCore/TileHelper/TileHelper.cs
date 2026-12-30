#nullable enable
using System;
using AurCore.API;

namespace AurCore.TileHelper;

public sealed class TileHelper : ITileHelper
{
    public string Contract => "AurCore.TileHelper/1";

    public CityPlacementDecision Plan(in CityPlacement input)
    {
        int border = input.Automatic ? 3 : 2;
        long x = (long)input.AnchorX + input.OffsetX, y = (long)input.AnchorY + input.OffsetY;
        if (input.Width <= 0 || input.Height <= 0 || x < border || y < border ||
            x + input.Width + border > input.WorldWidth || y + input.Height + border > input.WorldHeight)
            return new(false, default, "建筑超出世界边界。");
        var origin = new CityOrigin((int)x, (int)y);
        if (input.Pending) return new(false, origin, "上次施工未确认，请先核对地图与记录。");
        if (input.Conflict) return new(false, origin, "建筑与保护区或实体冲突。");
        if (input.Automatic && !input.Force)
        {
            if (input.ManualOnly) return new(false, origin, "该规则仅允许手动施工。");
            if (input.Completed || input.Marker) return new(false, origin, "该世界已施工或标记已存在。");
        }
        return new(true, origin, "");
    }

    public CityOrigin? Resolve(CityOrigin origin, CityOrigin global, CityOrigin relative, int width, int height)
    {
        long x = (long)origin.X + global.X + relative.X, y = (long)origin.Y + global.Y + relative.Y;
        return x >= 0 && y >= 0 && x < width && y < height ? new((int)x, (int)y) : null;
    }

    public bool Switch(in CitySwitchInput input) =>
        input.Allowed && !input.Cooling && input.Width is 1 or 2 && input.Width == input.Height &&
        (long)input.X + input.Width - 1 == input.TargetX && (long)input.Y + input.Height - 1 == input.TargetY;

    public CityRegionDecision Region(in CityRegionInput input)
    {
        if (input.Inside.IsDefaultOrEmpty) return default;
        // Preserve file order. Once entered, finish that rectangle before considering another.
        var chosen = input.Inside[0];
        foreach (var item in input.Inside)
        {
            if (item.Latched) return default;
            if (item.Id == input.Dwelling) chosen = item;
        }
        if (input.Suppressed || chosen.Cooling) return new(null, null, true, 0);
        long elapsed = input.Dwelling == chosen.Id ? Math.Max(0, input.ElapsedMs) : 0;
        return elapsed < chosen.DwellMs
            ? new(chosen.Id, null, false, (int)(chosen.DwellMs - elapsed))
            : new(null, chosen.Id, true, 0);
    }

    public void Probe()
    {
        var input = new CityPlacement(5, 6, 60, 50, 12, 10, -2, 3, true, false, false, false, false, false, false);
        if (Plan(input) != new CityPlacementDecision(true, new(10, 13), "") ||
            Plan(input with { Force = true, Conflict = true }).Paste ||
            Resolve(new(10, 13), new(1, 2), new(4, 3), 60, 50) != new CityOrigin(15, 18) ||
            !Switch(new(2, 2, 2, 2, 3, 3, true, false)) ||
            Region(new([new("r", 0, 0, true, false)], null, 0, false)).Fire != null)
            throw new InvalidOperationException("TileHelper check failed.");
    }
}
