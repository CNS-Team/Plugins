using System;
using AurCore.API;

namespace AurCore.AntiCheatingTool;

public sealed class AntiCheatingToolPlugin : IAntiCheatingTool
{
    public string Contract => "AurCore.AntiCheatingTool/1";

    public bool Contains(GuardZone zone, int x, int y)
    {
        if (zone.SpawnX <= 0 || zone.BaseY <= 0 || x < 0 || y < 0) return false;
        long offset = Math.Abs((long)x - zone.SpawnX);
        return y <= zone.BaseY
            ? zone.Sky && offset <= zone.Radius
            : y - zone.BaseY <= zone.Depth && offset <= zone.BelowRadius;
    }

    public bool Allow(GuardUse use) => use.Permitted && use.ProgressAllowed &&
        (!use.RestrictedInZone || !Contains(use.Zone, use.X, use.Y));

    public bool TooFar(GuardDrop drop)
    {
        if (drop.Slot != drop.NewSlot || drop.Distance < 0) return false;
        double dx = drop.X - (drop.CenterX + drop.VelocityX);
        double dy = drop.Y - (drop.CenterY + drop.VelocityY);
        double limit = drop.Distance * 16d;
        return double.IsFinite(dx) && double.IsFinite(dy) && dx * dx + dy * dy >= limit * limit;
    }

    public bool Chest(int limit, int current, int target, bool slotChange)
    {
        // Negative indices identify closed chests and personal storage.
        if (target < 0) return true;
        if (limit <= 0) return false;
        if (slotChange) return current == target;
        return current < 0 || current == target || limit > 1;
    }

    public void Probe()
    {
        var zone = new GuardZone(100, 60, 5, true, 2, 1);
        if (!Contains(zone, 105, 60) || Contains(zone, 102, 61) ||
            Allow(new(zone, 100, 62, true, true, true)) || !Allow(new(zone, 100, 63, true, true, true)) ||
            TooFar(new(400, 400, 3, 160, 100, 100, 100, 13, 0)) ||
            !TooFar(new(400, 400, 3, 160, 100, 100, 100, 12, 0)) ||
            Chest(1, 0, 1, false) || !Chest(1, 0, -1, false))
            throw new InvalidOperationException("AntiCheatingTool 规则自检失败。");
    }
}
