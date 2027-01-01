using Terraria;
using TShockAPI;
namespace VeinMiner;

public static class Expansion
{
    public static int GetBlankSlot(this TSPlayer tsp)
    {
        var num = 0;
        for (int i = 0; i < 50; i++) if (tsp.TPlayer.inventory[i].type == 0) num++;
        return num;
    }

    public static bool IsSpaceEnough(this TSPlayer tsp, Item item, int stack)
    {
        var available = 0;
        int id = item.type;
for (var i = 0; i < 50; i++)
        {
            var s = tsp.TPlayer.inventory[i];
            if (available < stack)
            {
                if (s.type == id)
                {
                    available += s.maxStack - s.stack;
                }
                else if (s.type == 0)
                {
                    available += item.maxStack;
                }
            }
            else
            {
                break;
            }
        }
        return available >= stack;
    }
}
