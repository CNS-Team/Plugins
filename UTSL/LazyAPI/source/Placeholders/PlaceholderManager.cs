using System.Collections.Generic;
using TShockAPI;

namespace PlaceholderAPI;

public sealed class PlaceholderAPI
{
    public static PlaceholderAPI Instance { get; } = new();
    public readonly PlaceholderManager placeholderManager = new();
}

public class PlaceholderManager
{
    private readonly HashSet<string> keys = new();

    public void Register(string key)
    {
        System.ArgumentException.ThrowIfNullOrEmpty(key);
        lock (keys) keys.Add(key);
    }

    public void Deregister(string key)
    {
        lock (keys) keys.Remove(key);
    }

    public string GetText(string text, TSPlayer player)
    {
        // Each world can format different players concurrently.
        var character = player.TPlayer;
        var values = new Dictionary<string, string>
        {
            ["{player}"] = player.Name,
            ["{group}"] = player.Group.Name,
            ["{helditem}"] = character.HeldItem.type.ToString(),
            ["{playerDead}"] = player.Dead ? "已死亡" : "存活",
            ["{playerMaxHP}"] = character.statLifeMax.ToString(),
            ["{playerMaxMana}"] = character.statManaMax.ToString(),
            ["{playerHP}"] = character.statLife.ToString(),
            ["{playerMana}"] = character.statMana.ToString(),
            ["{region}"] = player.CurrentRegion?.Name ?? "无"
        };
        lock (keys)
        {
            foreach (string key in keys) values.TryAdd(key, "");
        }
        Hooks.OnGetText(values, player);
        foreach (var pair in values) text = text.Replace(pair.Key, pair.Value);
        return text;
    }
}
