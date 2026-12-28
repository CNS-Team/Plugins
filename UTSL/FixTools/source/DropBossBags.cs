using Microsoft.Xna.Framework;
using Terraria;
using TerrariaApi.Server;
using TShockAPI;
using static FixTools.FixTools;
using static FixTools.PlayerState;
using static FixTools.Utils;
using UnifierTSL;
using UnifierTSL.Servers;

namespace FixTools;

internal class DropBossBags
{

    /// <summary>兼容寻址：取首个运行中的服务器上下文</summary>
    private static ServerContext Root => UnifiedServerCoordinator.Servers.FirstOrDefault(s => s != null && s.IsRunning)!;

    #region 宝藏袋掉落事件
    public static void OnDropBossBag(DropBossBagEventArgs args)
    {
        if (!Config.TpBagEnabled) return;
        var npc = Root.Main.npc[args.NpcArrayIndex];

        // 计算宝藏袋位置（Boss死亡位置）
        Vector2 bagPos = new Vector2(args.Position.X, args.Position.Y);
        var plrs = TShock.Players.Where(p => p != null && p.RealPlayer && p.Active && p.IsLoggedIn).ToList();
        foreach (var plr in plrs)
        {
            // 将新的宝藏袋位置添加到列表末尾（最近的在最后）
            var data = GetData(plr.Name);

            if (!data.BagPos.Contains(bagPos))
                data.BagPos.Add(bagPos);

            // 限制列表大小，只保留最近10个
            if (data.BagPos.Count > 10)
                data.BagPos.RemoveAt(0);// 移除最早的元素（索引0）

            // 处理死亡玩家复活
            // 幽灵态（PGameAPI「BOSS 死亡幽灵模式」）交由该模块自行释放：它在 OnGameUpdate 里
            // 只要记录还在、发现 !TPlayer.ghost 就会再次压回幽灵，与这里的强制复活对撞成"横跳"。
            // 幽灵模式未开启时 TPlayer.ghost 恒为 false，行为与改动前逐字一致（零风险）。
            if (plr.Dead && !plr.TPlayer.ghost)
            {
                plr.RespawnTimer = 0; // 立即复活
                plr.Spawn(PlayerSpawnContext.ReviveFromDeath); // 触发复活
                plr.SendMessage(Grad($"因击败[c/FF5149:{npc.FullName}]正为你自动复活!"), color);
            }
        }
    }

    // 处理宝藏袋传送
    public static void TpBag(string text, TSPlayer plr)
    {
        if (!Config.TpBagEnabled)
        {
            plr.SendMessage(Grad("宝藏袋传送功能未启用!"), color);
            return;
        }

        var data = GetData(plr.Name);

        // 检查玩家是否有位置列表
        if (data.BagPos.Count == 0)
        {
            plr.SendMessage(Grad("当前[c/FF5149:没有可用的]宝藏袋位置!"), color);
            return;
        }

        // 获取并移除列表的最后一个元素（最近的位置）
        int lastIndex = data.BagPos.Count - 1;
        Vector2 bagPos = data.BagPos[lastIndex];
        plr.Teleport(bagPos.X, bagPos.Y);
        data.BagPos.RemoveAt(lastIndex);

        // 显示剩余位置数量
        var mess = data.BagPos.Count > 0 ? $"[{PluginName}]：还有 [c/3FAEDB:{data.BagPos.Count}] 个宝藏袋位置可用" :
                                           $"[{PluginName}]：这是 [c/FF534A:最后一个] 宝藏袋位置";

        plr.SendMessage(Grad(mess), color);
    }
    #endregion
}
