namespace EdgeStitch.Core;

internal static class AdmissionPolicy
{
    internal const string Key = "Pigeon.Rpg.Admission.v1";
    internal const string Unavailable = "RPG 准入服务未就绪，两侧入口暂时关闭。";

    // 在调用时取委托，卸载后不保留旧插件对象。空字符串同样是拒绝。
    public static string? Check<TPlayer, TWorld>(TPlayer player, TWorld world,
        bool required, Func<TPlayer, TWorld, string?>? legacy, Action<string> warn)
    {
        try
        {
            if (required)
            {
                if (AppDomain.CurrentDomain.GetData(Key) is not Func<TPlayer, TWorld, string?> provider)
                {
                    warn("RPG 准入未注册或委托类型不符。");
                    return Unavailable;
                }
                if (provider(player, world) is string reason)
                    return string.IsNullOrWhiteSpace(reason) ? "暂不满足 RPG 准入条件。" : reason;
            }
            return legacy?.Invoke(player, world);
        }
        catch (Exception ex)
        {
            warn($"准入检查异常：{ex.GetType().Name}");
            return "暂时无法确认地图准入条件。";
        }
    }

    internal static bool CanJoinInitially(int index) => index == 1;

    // 被推回数格不算主动离开。松键且离开触边线，或主动退至更深处后再触发。
    internal static bool HoldEdge(bool east, int edgeTile, float x, int width, bool pushing)
    {
        float distance = east ? edgeTile * 16f - x - width : x - edgeTile * 16f;
        return distance <= 0 || (pushing && distance < 16 * 16);
    }
}
