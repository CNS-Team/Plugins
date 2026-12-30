# VeinMiner

AurCore 的同矿连挖规则插件。入口为 `AurCore.VeinMiner.VeinMinerPlugin`，实现 `IVeinMiner`，契约为 `AurCore.VeinMiner/1`。使用 .NET 10 和 AurCore.API。规则只返回开关、矿种、进度判断和预算，实际挖掘、掉落和保护由宿主执行。

## 玩法

- 角色需要 `veinminer` 权限。输入 `/vm` 切换，或用 `/vm on`、`/vm off`、`/vm 开启`、`/vm 关闭`。别名为 `/veinminer` 和 `/连锁挖矿`。每次入图默认关闭。
- 持镐正常挖掉第一格后才会继续。仅搜索八方向相连的同种矿石，横纵各距首格最多 12 格，横纵各距玩家最多 24 格。每次含首格最多 64 格，最长 3 秒。每图每帧最多额外开采 4 格、检查 24 个候选。
- 支持铜、锡、铁、铅、银、钨、金、铂金、魔矿、猩红矿、陨石、狱石，以及困难模式的钴、钯金、秘银、山铜、精金、钛金。叶绿矿还需要击败全部三位机械首领。每格都要满足原生镐力和建造许可。
- 已记录为玩家放置的矿、带线或涂色等改造矿、紧靠家具的方块会跳过。不能判定为可挖的地块不会用来延伸矿脉。换镐、切图、离开、失去权限或关闭连挖会中止。物品在原矿脉处按原生规则掉落，需自行拾取。

## 配置与构建

宿主设置文件 `Settings/VeinMiner.json` 默认关闭。生存和 RPG 可按地图启用，空的 `Worlds` 指当前实例全部地图。`Permission` 可额外限制权限，基础权限 `veinminer` 始终需要。可选 `Group` 包含继承组，`DirectOnly` 设为 true 时只匹配直属组。

```json
{
  "Enabled": false,
  "Worlds": [],
  "Permission": "veinminer",
  "Group": null,
  "DirectOnly": false
}
```

在插件目录内使用已提供的 SDK 构建。

```text
dotnet build AurCore.VeinMiner.csproj -c Release -p:AurCoreApiPath=<AurCore.API.dll 的绝对路径>
```
