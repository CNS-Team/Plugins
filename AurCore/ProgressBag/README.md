# ProgressBag

进度礼包规则插件。程序集 `AurCore.ProgressBag`，入口 `AurCore.ProgressBag.ProgressBagPlugin`，实现独立 SDK 的 `IProgressBag`，契约 `AurCore.ProgressBag/1`。

- `/领取 新手礼包`、`/礼包 r 礼包名`、`/bag rall`、`/bag list [页码]` 使用 `bag.use`。重置 `/bag reset` 另需 `bag.admin`。
- 生存、RPG 分别配置礼包。多条进度条件需全部满足，一条内可用 `|` 和 `!`。未知进度取反也无法通过。可领取组按当前组名精确匹配。
- 单人角色只查看。领取使用服务器角色，跨地图共享记录。配置命令转为静默指令并保留玩家身份。新手包和 `firework {0}` 只请求一次庆祝效果。
- 0.2.0 的模板支持 `·give {0} 物品编号 数量 [前缀]` 与 `·firework {0}`。也可写 `{name}`。每条给物占用一个普通背包空位，连同物品目录最多 50 项。只含烟花的空礼包会被拒绝。
- 宿主负责权限、实时进度、物品校验、幂等流水及实际发放。未确认或部分完成时保留记录，请核对宿主回执。

默认关闭。实例配置位于 `Settings/ProgressBag.json`。规则 DLL 只引用 `AurCore.API.dll` 和基础类库。
