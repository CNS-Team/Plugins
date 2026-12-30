using System;
using System.Collections.Generic;
using System.Globalization;
using AurCore.API;

namespace AurCore.FixTools;

public sealed class FixToolsPlugin : IFixTools
{
    public string Contract => "AurCore.FixTools/1";

    public FixCommand Parse(string line)
    {
        if (line.Length is < 2 or > 250 || line[0] is not ('/' or '·') ||
            line.AsSpan().ContainsAny('\r', '\n', '\0')) return default;
        var text = line[1..].Trim();
        int space = text.AsSpan().IndexOfAny(' ', '\t');
        string command = (space < 0 ? text : text[..space]).ToLowerInvariant();
        string args = space < 0 ? "" : text[(space + 1)..].Trim();
        FixCommand usage = new(FixAction.Usage);
        if (command is "进度锁" or "pprogress") return args.Length == 0 ? new(FixAction.Progress) : usage;
        if (command is "pworld" or "地图维护") return args.ToLowerInvariant() switch
        {
            "" or "status" or "状态" => new(FixAction.MapStatus),
            "archive" or "归档" => new(FixAction.Archive),
            _ => usage
        };
        bool backup = command is "pbackup" or "备份查询";
        if (!backup && command is not ("prestore" or "备份恢复")) return default;
        if (args.Length == 0) return usage;
        string name;
        if (args[0] == '"')
        {
            int end = args.IndexOf('"', 1);
            if (end < 2 || end + 1 < args.Length && !char.IsWhiteSpace(args[end + 1])) return usage;
            name = args[1..end];
            args = args[(end + 1)..].Trim();
        }
        else
        {
            int at = args.AsSpan().IndexOfAny(' ', '\t');
            name = at < 0 ? args : args[..at];
            args = at < 0 ? "" : args[(at + 1)..].Trim();
            if (!backup && name is "confirm" or "确认" && Guid.TryParseExact(args, "N", out var id) && id != Guid.Empty)
                return new(FixAction.Confirm, Confirmation: id.ToString("N"));
            if (!backup && name is "cancel" or "取消" && args.Length == 0) return new(FixAction.Cancel);
        }
        if (name.Length is < 1 or > 32 || name.Trim() != name || name.Contains('"')) return usage;
        if (backup) return args.ToLowerInvariant() switch
        {
            "" or "list" or "列表" => new(FixAction.List, name),
            "save" or "创建" => new(FixAction.Backup, name),
            _ => usage
        };
        string[] parts = args.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 1 or > 3 ||
            !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
            return usage;
        if (parts.Length == 1) return new(FixAction.Compare, name, number);
        string mode = parts[1].ToLowerInvariant();
        if (parts.Length == 2 && mode is "stats" or "永久") return new(FixAction.Stats, name, number);
        if (parts.Length != 3 || mode is not ("slots" or "槽位")) return usage;
        var slots = new List<int>();
        foreach (var part in parts[2].Split(','))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int slot) ||
                slot >= 350 || slot is 58 or 179 || slots.Count == 12 || slots.Contains(slot)) return usage;
            slots.Add(slot);
        }
        return new(FixAction.Slots, name, number, slots.ToArray());
    }

    public bool Recover(in FixItemChange item) =>
        item.Eligible && !item.Currency && item.Matched && item.Type > 0 &&
        item.Before >= 0 && item.After > item.Before && item.After - item.Before <= item.RemainingDeficit;

    // A locked pillar must still appear, otherwise the celestial event may never advance.
    public bool Block(bool preserveSpawn, bool strike, long utcTicks, long unlockTicks) =>
        (strike || !preserveSpawn) && utcTicks < unlockTicks;

    public FixMilestone[] Schedule() =>
    [
        new("史莱姆王", [50]), new("克苏鲁之眼", [4]), new("世界吞噬者", [13, 14, 15]),
        new("克苏鲁之脑", [266, 267]), new("蜂后", [222]), new("巨鹿", [668]),
        new("骷髅王", [35, 36]), new("血肉墙", [113, 114, 115, 116]), new("史莱姆皇后", [657]),
        new("双子魔眼", [125, 126]), new("毁灭者", [134, 135, 136]),
        new("机械骷髅王", [127, 128, 129, 130, 131]), new("猪龙鱼公爵", [370]),
        new("世纪之花", [262, 263, 264]), new("光之女皇", [636]), new("石巨人", [245, 246, 247, 248, 249]),
        new("拜月教教徒", [439]), new("四柱", [493, 507, 422, 517], true),
        new("月亮领主", [396, 397, 398, 400, 401])
    ];

    public void Probe()
    {
        var sample = new FixItemChange(2, 1, 37, 36, false, true, true);
        if (Parse("/prestore \"试 玩\" 7 slots 0,99") is not { Action: FixAction.Slots, Number: 7, Slots.Length: 2 } ||
            Parse("/prestore 试 7 slots 58").Action != FixAction.Usage ||
            Parse("/prestore 试").Action != FixAction.Usage || !Recover(sample) ||
            Recover(sample with { Currency = true }) || Recover(sample with { RemainingDeficit = 35 }) ||
            Schedule().Length != 19 || Block(true, false, 2, 3) || !Block(true, true, 2, 3) || Block(false, true, 3, 3))
            throw new InvalidOperationException("FixTools 规则自检失败。");
    }
}
