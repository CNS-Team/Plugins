using System;
using System.Collections.Immutable;
using System.Globalization;
using AurCore.API;

namespace AurCore.ProgressBag;

public sealed class ProgressBagPlugin : IProgressBag
{
    public string Contract => "AurCore.ProgressBag/1";

    public void Probe()
    {
        if (Parse("领取", ["新手礼包"]).Action != RewardBagAction.Claim ||
            Check(new(false, true, true, "", [], [], ImmutableDictionary<string, bool>.Empty)) != RewardBagDecision.Personal ||
            Silent("/buff 1") != "·buff 1" || Silent("·/buff 1") != null)
            throw new InvalidOperationException("ProgressBag 规则自检失败。");
    }

    public RewardBagInput Parse(string root, string[] arguments)
    {
        if (root == "领取") return arguments is [var name] && !string.IsNullOrWhiteSpace(name)
            ? new(RewardBagAction.Claim, name) : default;
        if (root != "礼包" && !root.Equals("bag", StringComparison.OrdinalIgnoreCase)) return default;
        if (arguments.Length == 0) return new(RewardBagAction.Help);
        return arguments[0].ToLowerInvariant() switch
        {
            "help" when arguments.Length == 1 => new(RewardBagAction.Help),
            "list" when arguments.Length == 1 => new(RewardBagAction.List),
            "list" when arguments.Length == 2 && int.TryParse(arguments[1], NumberStyles.None,
                CultureInfo.InvariantCulture, out int page) && page > 0 => new(RewardBagAction.List, Page: page),
            "r" when arguments.Length == 2 && !string.IsNullOrWhiteSpace(arguments[1])
                => new(RewardBagAction.Claim, arguments[1]),
            "rall" when arguments.Length == 1 => new(RewardBagAction.All),
            "reset" when arguments.Length == 1 => new(RewardBagAction.Reset),
            _ => default
        };
    }

    public RewardBagDecision Check(RewardBagRequest request)
    {
        if (!request.ServerCharacter) return RewardBagDecision.Personal;
        if (!request.Alive) return RewardBagDecision.Dead;
        if (!request.ProgressReady || request.Progress == null || request.Limits.IsDefault || request.Groups.IsDefault)
            return RewardBagDecision.Unavailable;
        foreach (var limit in request.Limits)
        {
            bool matched = false;
            foreach (var part in limit.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                bool negate = part.StartsWith('!');
                var key = negate ? part[1..] : part;
                if (key.Length != 0 && request.Progress.TryGetValue(key, out bool status) && status != negate)
                {
                    matched = true;
                    break;
                }
            }
            if (!matched) return RewardBagDecision.Progress;
        }
        return request.Groups.IsEmpty || request.Groups.Contains(request.Group)
            ? RewardBagDecision.Allow : RewardBagDecision.Group;
    }

    public string? Silent(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        foreach (char c in command) if (char.IsControl(c) || c is '\u2028' or '\u2029') return null;
        string text = command.Trim();
        if (text[0] is '/' or '·' or '.') text = text[1..];
        return text.Length is < 1 or > 249 || char.IsWhiteSpace(text[0]) || text[0] is '/' or '·' or '.'
            ? null : "·" + text;
    }
}
