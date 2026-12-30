using System;
using System.Globalization;
using AurCore.API;

namespace AurCore.TeleportRequest;

public sealed class TeleportRequestPlugin : ITeleportRequest
{
    public string Contract => "AurCore.TeleportRequest/1";

    public TeleportCommand Parse(string root)
    {
        bool Is(string alias) => string.Equals(root, alias, StringComparison.OrdinalIgnoreCase);

        if (Is("tpa")) return TeleportCommand.Send;
        if (Is("tpahere")) return TeleportCommand.Here;
        if (Is("接受tp") || Is("atp")) return TeleportCommand.Accept;
        if (Is("拒绝tp") || Is("dtp")) return TeleportCommand.Deny;
        if (Is("自动接受tp") || Is("autoaccept")) return TeleportCommand.AutoAccept;
        if (Is("自动拒绝tp") || Is("autodeny")) return TeleportCommand.AutoDeny;
        if (Is("tpallow")) return TeleportCommand.ToggleBlock;
        return TeleportCommand.None;
    }

    public TeleportRoute Decide(bool allowed, TeleportPreference preference, bool privileged)
    {
        if (privileged) return TeleportRoute.Automatic;
        if (!allowed) return TeleportRoute.Refuse;
        return preference switch
        {
            TeleportPreference.Manual => TeleportRoute.Ask,
            TeleportPreference.Accept => TeleportRoute.Automatic,
            _ => TeleportRoute.Refuse
        };
    }

    public TeleportPreference Toggle(TeleportPreference previous, bool accept)
    {
        var requested = accept ? TeleportPreference.Accept : TeleportPreference.Deny;
        if (previous == TeleportPreference.Manual) return requested;
        return previous == requested ? TeleportPreference.Manual : previous;
    }

    public TeleportTiming Schedule(long now, int seconds, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(now);
        if (seconds is < 1 or > 86400) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (count is < 0 or > 86400) throw new ArgumentOutOfRangeException(nameof(count));

        checked
        {
            long interval = seconds * 1000L;
            return new(interval, now + interval, now + (count + 1L) * interval);
        }
    }

    public string Reminder(string sender, bool here, long confirmation = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(confirmation);
        string actions = confirmation == 0
            ? "输入 /接受tp 或 /atp 接受，/拒绝tp 或 /dtp 拒绝。"
            : string.Create(CultureInfo.InvariantCulture,
                $"上一条请求已失效，输入 /atp {confirmation} 接受，/dtp {confirmation} 拒绝。");
        return here
            ? $"玩家「{Name(sender)}」请求你传送到对方的位置。{actions}"
            : $"玩家「{Name(sender)}」请求传送到你的位置。{actions}";
    }

    public string Sent(string target, bool here) => here
        ? $"已向玩家「{Name(target)}」发出传送请求，邀请对方到你的位置。"
        : $"已向玩家「{Name(target)}」发出传送请求，等待对方同意你前往。";

    public string Completed(string other, bool here, bool recipient) => here == recipient
        ? $"已传送到玩家「{Name(other)}」的位置。"
        : $"玩家「{Name(other)}」已传送到你的位置。";

    private static string Name(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "未命名";
        char[]? clean = null;
        for (int i = 0; i < value.Length; i++)
        {
            if (char.IsSurrogatePair(value, i))
            {
                i++;
                continue;
            }
            char c = value[i];
            if (c is '[' or ']' or '<' or '>' or '「' or '」' ||
                char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate)
                (clean ??= value.ToCharArray())[i] = '�';
        }
        return clean == null ? value : new string(clean);
    }
}
