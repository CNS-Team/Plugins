using System;
using System.Globalization;
using AurCore.API;

namespace AurCore.CGive;

public sealed class CGivePlugin : ICGive
{
    public string Contract => "AurCore.CGive/1";

    public void Probe()
    {
        if (Parse(["add", "Server", "-1", "/give", "{name}", "5"]) is not
            { Action: RewardGiveAction.Add, All: true, Server: true } ||
            Render(".give {name} 5", "测试") != "·give 测试 5" ||
            Render("/cgive reset", "测试") != null || Parse(["del", "0"]).Action != RewardGiveAction.Invalid)
            throw new InvalidOperationException("CGive 规则自检失败。");
    }

    public RewardGiveInput Parse(string[] arguments)
    {
        if (arguments.Length == 0) return new(RewardGiveAction.Help);
        switch (arguments[0].ToLowerInvariant())
        {
            case "add" when arguments.Length >= 4 && Name(arguments[1]) && Name(arguments[2]):
                string text = string.Join(' ', arguments, 3, arguments.Length - 3);
                return Render(text, "目标") == null ? default :
                    new(RewardGiveAction.Add, arguments[1], arguments[2], text);
            case "reset" when arguments.Length == 1:
                return new(RewardGiveAction.Reset);
            case "list" when arguments.Length == 1:
                return new(RewardGiveAction.List);
            case "list" when arguments.Length == 2 && int.TryParse(arguments[1], NumberStyles.None,
                CultureInfo.InvariantCulture, out int page) && page > 0:
                return new(RewardGiveAction.List, Page: page);
            case "del" when arguments.Length == 2 && long.TryParse(arguments[1], NumberStyles.None,
                CultureInfo.InvariantCulture, out long id) && id > 0:
                return new(RewardGiveAction.Delete, Id: id);
            default:
                return default;
        }
    }

    private static bool Name(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 64 || name != name.Trim()) return false;
        foreach (char c in name)
            if (char.IsControl(c) || c is '"' or '\\' or '{' or '}' or ';' or '\u2028' or '\u2029') return false;
        return true;
    }

    public string? Render(string template, string name)
    {
        if (string.IsNullOrWhiteSpace(template) || !Name(name)) return null;
        foreach (char c in template) if (char.IsControl(c) || c is ';' or '\u2028' or '\u2029') return null;
        string text = template.Trim();
        if (text[0] is '/' or '·' or '.') text = text[1..];
        if (text.Length == 0 || text[0] is '/' or '·' or '.' || char.IsWhiteSpace(text[0])) return null;
        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts[0].ToLowerInvariant() is "cgive" or "bag" or "礼包" or "领取" or "sr" or "赞助礼包") return null;
        for (int i = 0; i < parts.Length; i++)
        {
            if (i != 0 && parts[i] is "{name}" or "\"{name}\"")
                parts[i] = name.Contains(' ') ? "\"" + name + "\"" : name;
            else if (parts[i].Contains('{') || parts[i].Contains('}')) return null;
        }
        string command = "·" + string.Join(' ', parts);
        return command.Length <= 250 ? command : null;
    }
}
