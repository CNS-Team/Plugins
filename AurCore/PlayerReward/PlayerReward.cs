using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using AurCore.API;

namespace AurCore.PlayerReward;

public sealed class PlayerRewardPlugin : IPlayerReward
{
    public string Contract => "AurCore.PlayerReward/1";

    public void Probe()
    {
        if (Parse(["领取", "2"]) != new RewardSponsorInput(RewardSponsorAction.Get, 2) ||
            ClaimKey("银辉(困难)") != "流银(困难)" ||
            Quote(new(2, true, 8, false, 40, 40, 12, 2)) != new RewardSponsorQuote(80, 12, 28, 2, 4) ||
            Quote(new(1, false, 0, true, 0, 0, 100, 0)) != null)
            throw new InvalidOperationException("PlayerReward 规则自检失败。");
    }

    public RewardSponsorInput Parse(string[] arguments)
    {
        if (arguments.Length == 0) return new(RewardSponsorAction.List);
        return arguments[0].ToLowerInvariant() switch
        {
            "列表" or "list" when arguments.Length == 1 => new(RewardSponsorAction.List),
            "补领" or "pending" when arguments.Length == 1 => new(RewardSponsorAction.Pending),
            "领取" or "get" when arguments.Length == 1 => new(RewardSponsorAction.Get),
            "领取" or "get" when arguments.Length == 2 &&
                int.TryParse(arguments[1], NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                && number > 0 => new(RewardSponsorAction.Get, number),
            _ => default
        };
    }

    public string ClaimKey(string name)
    {
        const string suffix = "(困难)";
        bool hard = name.EndsWith(suffix, StringComparison.Ordinal);
        var key = (hard ? name[..^suffix.Length] : name) switch
        {
            "萤火" => "会员", "银辉" => "流银", "金曜" => "流金", "星冕" => "流星", "苍穹" => "流尊",
            var other => other
        };
        return hard ? key + suffix : key;
    }

    public ImmutableArray<RewardSponsorChoice> Eligible(ImmutableArray<RewardSponsorPack> packs,
        int mask, bool hardMode, bool replaceNormal)
    {
        if (packs.IsDefault || mask is < 0 or > 31) return default;
        var choices = ImmutableArray.CreateBuilder<RewardSponsorChoice>();
        var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < packs.Length; index++)
        {
            var pack = packs[index];
            if (string.IsNullOrWhiteSpace(pack.Name) || pack.Groups.IsDefaultOrEmpty) return default;
            string key = ClaimKey(pack.Name);
            if (!keys.Add(key)) return default;
            int best = 0;
            foreach (var group in pack.Groups)
            {
                int tier = group switch
                {
                    "会员" => 1, "流银" => 2, "流金" => 3, "流星" => 4, "流尊" => 5, _ => 0
                };
                if (tier == 0) return default;
                if ((mask & (1 << (5 - tier))) != 0) best = Math.Max(best, tier);
            }
            if (best == 0 || pack.Hard && !hardMode) continue;
            choices.Add(new(index, key, best));
            if (replaceNormal && pack.Hard && !string.IsNullOrWhiteSpace(pack.Replaces))
                replaced.Add(ClaimKey(pack.Replaces));
        }
        if (replaced.Count != 0)
            for (int i = choices.Count - 1; i >= 0; i--)
                if (!packs[choices[i].Index].Hard && replaced.Contains(choices[i].Key)) choices.RemoveAt(i);
        return choices.ToImmutable();
    }

    public RewardSponsorQuote? Quote(RewardSponsorRequest request)
    {
        int tier = request.Tier;
        int weight = request.Hard ? 2 : 3;
        if (tier is < 0 or > 5 || request.Mask is < 0 or > 31 ||
            tier != 0 && (request.Mask & (1 << (5 - tier))) == 0 ||
            request.Room < 0 || request.Paid < 0 || request.Goal < request.Paid ||
            request.Goal > (request.Rpg ? 12000 : 1500) * weight / 5 ||
            request.RevivePaid < -1 || request.RevivePaid > 4 * weight) return null;

        ReadOnlySpan<int> totals = request.Rpg ? [0, 2000, 4000, 5000, 10000, 12000] : [0, 100, 200, 400, 800, 1500];
        int goal = Math.Max(request.Goal, totals[tier] * weight / 5);
        int left = goal - request.Paid;
        int credit = (int)Math.Min(left, request.Room);
        int target = tier is >= 1 and <= 4 && (request.Mask & 1) == 0 ? tier * weight : 0;
        int coins = target == 0 ? 0 : request.RevivePaid < 0 ? -1 : Math.Max(0, target - request.RevivePaid);
        return new(goal, credit, left - credit, coins, target);
    }
}
