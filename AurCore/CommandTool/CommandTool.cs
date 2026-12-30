#nullable enable
using System;
using AurCore.API;

namespace AurCore.CommandTool;

public sealed class CommandTool : ICommandTool
{
    public string Contract => "AurCore.CommandTool/1";

    public CityPointDecision Point(in CityPointInput input)
    {
        if (!input.RealEntity || !input.Near)
            return new(input.Bound && input.Kind == CityPointKind.SignConfirm, false, false, false);
        if (input.Selecting && input.Kind != CityPointKind.SignConfirm) return new(true, true, false, false);
        if (!input.Bound) return default;
        bool fire = input.Allowed && !input.Cooling;
        // Let vanilla toggle a normal switch even when the command is cooling down.
        if (input.Kind == CityPointKind.Switch) return new(false, false, fire, false);
        fire &= !input.Strict || input.SameText;
        if (input.Kind == CityPointKind.SignRead)
            return input.Click ? new(true, false, fire, true) : default;
        if (input.TextChanged) return new(!input.CanChangeText, false, false, false);
        return new(true, false, input.Confirm && !input.Suppressed && fire, false);
    }

    public CityRegionDecision Region(in CityRegionInput input)
    {
        if (input.Inside.IsDefaultOrEmpty) return default;
        if (input.Suppressed) return new(null, null, true, 0);
        var chosen = input.Inside[0];
        foreach (var item in input.Inside)
            if (item.Priority > chosen.Priority || item.Priority == chosen.Priority &&
                string.Compare(item.Id, chosen.Id, StringComparison.OrdinalIgnoreCase) < 0)
                chosen = item;
        if (chosen.Cooling || chosen.Latched) return default;
        long elapsed = string.Equals(input.Dwelling, chosen.Id, StringComparison.OrdinalIgnoreCase)
            ? Math.Max(0, input.ElapsedMs) : 0;
        return elapsed < chosen.DwellMs
            ? new(chosen.Id, null, false, (int)(chosen.DwellMs - elapsed))
            : new(null, chosen.Id, true, 0);
    }

    public bool Protect(int left, int top, int right, int bottom, int margin, int x1, int y1, int x2, int y2)
    {
        long m = Math.Clamp(margin, 0, 20);
        return left - m <= x2 && right + m >= x1 && top - m <= y2 && bottom + m >= y1;
    }

    public void Probe()
    {
        var input = new CityPointInput(CityPointKind.Switch, true, true, false, true, true,
            true, true, true, true, false, false, false, false);
        if (Point(input) != new CityPointDecision(false, false, true, false) ||
            Point(input with { Kind = CityPointKind.SignConfirm, Suppressed = true }).Fire ||
            Region(new([new("b", 1, 0, false, false), new("a", 1, 0, false, false)], null, 0, false)).Fire != "a" ||
            !Protect(10, 10, 12, 12, 5, 17, 17, 20, 20))
            throw new InvalidOperationException("CommandTool check failed.");
    }
}
