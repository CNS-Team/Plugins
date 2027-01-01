using TShockAPI;

namespace PlayerReward;

internal static class SponsorGroups
{
    private static readonly string[] Names = ["流尊","流星","流金","流银","会员"];
    private static readonly IReadOnlySet<string>[] Sets = Enumerable.Range(0,32)
        .Select(mask => (IReadOnlySet<string>)Names.Where((_,i) => (mask & 1<<i)!=0).ToHashSet(StringComparer.Ordinal)).ToArray();
    internal static IReadOnlySet<string> FromMask(int mask) => Sets[mask];
    internal static int Tier(IReadOnlySet<string> eligible,IReadOnlySet<string> assigned)
    {
        for(int n=0;n<Names.Length;n++)if(eligible.Contains(Names[n]) && assigned.Contains(Names[n]))return 5-n;
        return 0;
    }
    internal static int Read(TSPlayer player) => player.GetData<Func<int>>("Pigeon.SponsorMask.v1")?.Invoke() ?? -1;
}
