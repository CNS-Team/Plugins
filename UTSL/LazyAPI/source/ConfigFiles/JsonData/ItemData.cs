using Newtonsoft.Json;
using Terraria;
using UnifierTSL.Servers;

namespace LazyAPI.ConfigFiles.JsonData;

[JsonObject]
public class ItemData
{
    public int type, stack;
    public byte prefix;
    public bool favorited;
    public static implicit operator ItemData(Item item)
    {
        return new ItemData
        {
            type = item.type,
            stack = item.stack,
            prefix = item.prefix,
            favorited = item.favorited
        };
    }

    public static implicit operator Item(ItemData data) =>
        data.ToItem(Utility.GameProgress.ResolveWorld(null)
            ?? throw new InvalidOperationException("Use ItemData.ToItem(world) in multi-world hosts."));

    public Item ToItem(ServerContext world)
    {
        var item = new Item();
        item.SetDefaults(world, type);
        item.stack = stack;
        item.prefix = prefix;
        item.favorited = favorited;
        return item;
    }
}