using System;
using System.Collections.Generic;
using AurCore.API;

namespace AurCore.HouseRegion;

public sealed class HouseRegionPlugin : IHouseRegion
{
    public string Contract => "AurCore.HouseRegion/1";

    public HouseClaim Check(in HouseRequest request, ReadOnlySpan<HousePlot> otherPlotsOnMap)
    {
        var name = request.Name;
        if (string.IsNullOrEmpty(name) || name.Length > 18 || name is "1" or "2" ||
            name.Equals("clear", StringComparison.OrdinalIgnoreCase)) return HouseClaim.Name;
        foreach (char c in name)
            if (!char.IsLetterOrDigit(c) && c is not ('_' or '-')) return HouseClaim.Name;

        var plot = request.Plot;
        if (plot.Width is < 10 or > 120 || plot.Height is < 10 or > 120) return HouseClaim.Size;
        if (plot.Left < 45 || plot.Top < 10 || plot.Right >= (long)request.MapWidth - 45 ||
            plot.Bottom >= (long)request.MapHeight - 10) return HouseClaim.Border;
        if (request.Duplicate) return HouseClaim.Duplicate;
        if (!request.Redefine && request.Owned >= 3) return HouseClaim.Quota;
        foreach (var other in otherPlotsOnMap)
            if (plot.Intersects(other)) return HouseClaim.Overlap;
        return HouseClaim.Allowed;
    }

    public bool Allows(in HouseAccess access, HouseRight right)
    {
        bool owner = access.Member == HouseMember.Owner || access.Administrator;
        bool manager = owner || access.Member == HouseMember.Manager;
        bool member = manager || access.Member == HouseMember.User;
        return right switch
        {
            HouseRight.Visit => member || access.PublicTravel,
            HouseRight.Edit => member,
            HouseRight.ManageUsers or HouseRight.SetLanding => manager,
            HouseRight.ManageOwners or HouseRight.Delete or HouseRight.SetPublic => owner,
            HouseRight.Redefine => access.Member == HouseMember.Owner,
            _ => false
        };
    }

    public HouseHome Home(ReadOnlySpan<HouseListing> houses)
    {
        var owned = new List<HouseListing>(3);
        foreach (var h in houses)
            if (h.Member == HouseMember.Owner) owned.Add(h);
        if (owned.Count == 0) return new(null, "没有自建房屋。用 /h list 查看可访问的房屋，再输入 /h tp 屋名。");
        if (owned.Count == 1) return new(owned[0].Name, null);
        owned.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return new(null, "请选择要回的房屋\n" + string.Join("\n", owned.ConvertAll(static h => $"/h tp {h.Name} · {h.Map}")));
    }

    public void Probe()
    {
        var request = new HouseRequest("试屋", new(60, 60, 69, 69), 4200, 1200, false, 2, false);
        var visitor = new HouseAccess(HouseMember.Visitor, false, true);
        if (Check(request, []) != HouseClaim.Allowed || Check(request, [new(69, 69, 88, 88)]) != HouseClaim.Overlap ||
            !Allows(visitor, HouseRight.Visit) || Allows(visitor, HouseRight.Edit) ||
            Home([new("甲", "西", HouseMember.Manager), new("乙", "东", HouseMember.Owner)]).Name != "乙")
            throw new InvalidOperationException("房屋规则自检失败。");
    }
}
