namespace HouseRegion;

internal static class HomeChoice
{
    internal static House? Resolve(IEnumerable<House> houses, int account, out string message)
    {
        var owned = houses.Where(h => account > 0 && h.Owner == account)
            .OrderBy(h => h.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        message = owned.Length switch
        {
            0 => "没有自建房屋。用 /h list 查看可访问的房屋，再输入 /h tp 屋名。",
            1 => "",
            _ => "请选择要回的房屋：\n" + string.Join("\n", owned.Select(h => $"/h tp {h.Name} · {h.Map}"))
        };
        return owned.Length == 1 ? owned[0] : null;
    }
}
