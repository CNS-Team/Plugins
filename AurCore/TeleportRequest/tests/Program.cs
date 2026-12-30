using System;
using System.Collections.Generic;
using AurCore.API;
using AurCore.TeleportRequest;

ITeleportRequest rules = new TeleportRequestPlugin();
int failed = 0, passed = 0;

Test("contract", () => Equal("AurCore.TeleportRequest/1", rules.Contract));

Test("command roots and aliases", () =>
{
    (string Root, TeleportCommand Command)[] commands =
    [
        ("tpa", TeleportCommand.Send), ("tpahere", TeleportCommand.Here),
        ("接受tp", TeleportCommand.Accept), ("atp", TeleportCommand.Accept),
        ("拒绝tp", TeleportCommand.Deny), ("dtp", TeleportCommand.Deny),
        ("自动接受tp", TeleportCommand.AutoAccept), ("autoaccept", TeleportCommand.AutoAccept),
        ("自动拒绝tp", TeleportCommand.AutoDeny), ("autodeny", TeleportCommand.AutoDeny),
        ("tpallow", TeleportCommand.ToggleBlock)
    ];
    foreach (var (root, command) in commands)
    {
        Equal(command, rules.Parse(root));
        Equal(command, rules.Parse(root.ToUpperInvariant()));
    }
    foreach (var root in new[] { "", " tpa", "/tpa", "·tpa", ".tpa", "tp", "tpa ", "tpab",
                                 "tpa 甲", "tpallow\n", "拒绝tp\0", "自动接受", "reload" })
        Equal(TeleportCommand.None, rules.Parse(root));
});

Test("manual consent, block and explicit override", () =>
{
    (TeleportPreference Mode, TeleportRoute Normal)[] routes =
    [
        (TeleportPreference.Manual, TeleportRoute.Ask),
        (TeleportPreference.Accept, TeleportRoute.Automatic),
        (TeleportPreference.Deny, TeleportRoute.Refuse)
    ];
    foreach (var (mode, normal) in routes)
    {
        Equal(normal, rules.Decide(true, mode, false));
        Equal(TeleportRoute.Refuse, rules.Decide(false, mode, false));
        Equal(TeleportRoute.Automatic, rules.Decide(true, mode, true));
        Equal(TeleportRoute.Automatic, rules.Decide(false, mode, true));
    }
    Equal(TeleportRoute.Refuse, rules.Decide(true, (TeleportPreference)42, false));
});

Test("toggle off before changing preference", () =>
{
    Equal(TeleportPreference.Accept, rules.Toggle(TeleportPreference.Manual, true));
    Equal(TeleportPreference.Deny, rules.Toggle(TeleportPreference.Manual, false));
    Equal(TeleportPreference.Manual, rules.Toggle(TeleportPreference.Accept, true));
    Equal(TeleportPreference.Manual, rules.Toggle(TeleportPreference.Deny, false));
    Equal(TeleportPreference.Accept, rules.Toggle(TeleportPreference.Accept, false));
    Equal(TeleportPreference.Deny, rules.Toggle(TeleportPreference.Deny, true));
});

Test("first reminder, expiry and zero reminders", () =>
{
    Equal(new TeleportTiming(3000, 3042, 12042), rules.Schedule(42, 3, 3));
    Equal(new TeleportTiming(1000, 1000, 1000), rules.Schedule(0, 1, 0));
    Equal(new TeleportTiming(86400000, 86400000, 7465046400000), rules.Schedule(0, 86400, 86400));
    Equal(new TeleportTiming(1000, long.MaxValue - 1000, long.MaxValue),
        rules.Schedule(long.MaxValue - 2000, 1, 1));
});

Test("invalid timing arguments", () =>
{
    Throws<ArgumentOutOfRangeException>(() => rules.Schedule(-1, 1, 0));
    Throws<ArgumentOutOfRangeException>(() => rules.Schedule(0, 0, 1));
    Throws<ArgumentOutOfRangeException>(() => rules.Schedule(0, 86401, 1));
    Throws<ArgumentOutOfRangeException>(() => rules.Schedule(0, 1, -1));
    Throws<ArgumentOutOfRangeException>(() => rules.Schedule(0, 1, 86401));
});

Test("next or expiry exceeds Int64", () =>
{
    Throws<OverflowException>(() => rules.Schedule(long.MaxValue - 999, 1, 0));
    Throws<OverflowException>(() => rules.Schedule(long.MaxValue - 1999, 1, 1));
});

Test("recipient reminders identify who moves", () =>
{
    const string actions = "输入 /接受tp 或 /atp 接受，/拒绝tp 或 /dtp 拒绝。";
    Equal("玩家「甲」请求传送到你的位置。" + actions, rules.Reminder("甲", false));
    Equal("玩家「甲」请求你传送到对方的位置。" + actions, rules.Reminder("甲", true));
    Equal("玩家「甲」请求你传送到对方的位置。上一条请求已失效，输入 /atp 123 接受，/dtp 123 拒绝。",
        rules.Reminder("甲", true, 123));
});

Test("sender receipts describe a pending request", () =>
{
    Equal("已向玩家「乙」发出传送请求，等待对方同意你前往。", rules.Sent("乙", false));
    Equal("已向玩家「乙」发出传送请求，邀请对方到你的位置。", rules.Sent("乙", true));
});

Test("completion addresses each side of both directions", () =>
{
    Equal("已传送到玩家「乙」的位置。", rules.Completed("乙", false, false));
    Equal("玩家「甲」已传送到你的位置。", rules.Completed("甲", false, true));
    Equal("玩家「乙」已传送到你的位置。", rules.Completed("乙", true, false));
    Equal("已传送到玩家「甲」的位置。", rules.Completed("甲", true, true));
});

Test("names stay plain and on one line", () =>
{
    const string name = "星 河🌙[c/ff0000:红]<色>「伪」\r\n\0\t\u0085\u2028\u2029\u202e\ud800";
    foreach (bool here in new[] { false, true })
    foreach (var text in new[] { rules.Reminder(name, here), rules.Sent(name, here),
                                  rules.Completed(name, here, false), rules.Completed(name, here, true) })
    {
        if (!text.Contains("星 河🌙", StringComparison.Ordinal) ||
            text.IndexOfAny(['[', ']', '<', '>', '\r', '\n', '\0', '\t', '\u0085', '\u2028', '\u2029', '\u202e', '\ud800']) >= 0 ||
            text.Contains("「伪」", StringComparison.Ordinal))
            throw new InvalidOperationException("Unsafe formatting or damaged player name.");
    }
});

Console.WriteLine($"Passed {passed}, failed {failed}.");
return failed == 0 ? 0 : 1;

void Test(string name, Action check)
{
    try
    {
        check();
        passed++;
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error)
    {
        failed++;
        Console.WriteLine($"FAIL {name} - {error.Message}");
    }
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
}

static void Throws<T>(Action check) where T : Exception
{
    try { check(); }
    catch (T) { return; }
    throw new InvalidOperationException("Expected exception was not thrown.");
}
