# TileHelper

生存和 RPG 的 WorldEdit 模板、定点施工与相对坐标触发。入口为 `AurCore.TileHelper.TileHelper`，契约为 `AurCore.TileHelper/1`。只引用 `AurCore.API.dll`。宿主负责文件、历史和权限，游戏线程负责实际图格与存档。

## 开始使用

在实例 `Settings/TileHelper.json` 放入严格 JSON。支持旧版中英文键。缺少文件时停用。示例默认关闭并限定手动施工。

```json
{
  "Enable": false, "ProtectSec3Regions": true,
  "WorldAutoBuilds": [{
    "WorldName": "Example", "Enabled": true, "Trigger": "ManualOnly",
    "Anchor": "Fixed", "FixedX": 120, "FixedY": 60,
    "SchematicPath": "schematic-entry.dat", "SaveAfterPaste": true
  }]
}
```

- 模板放在 `FeatureData/TileHelper/buildings`。旧默认目录名会映射到此目录。自定义目录限该插件数据目录下的一层普通目录。导入支持 `.dat`、`.sec3`、`.secl`，新文件统一写 WorldEdit `.dat`。不接收容器或方块实体模板。
- `/th` 与 `/tile` 要求 `tilehelper.command`。用 `/th worlds` 和 `/th origin [世界]` 核对目标，`/th reload` 手动重载。`/th save X1 Y1 X2 Y2 entry` 导出含端点选区，也可用 `/th save 已登记建筑名 entry`。用 `/th load entry X Y` 定点施工，`/th loadspawn entry X Y 出生X 出生Y` 同时调整出生点。
- `/th build now [世界]` 手动执行当前世界规则。`OnWorldLoad` 和 `OnServerStart` 可在地图就绪时自动施工。`Spawn` 以出生点为锚，`Fixed` 使用固定点。地面对齐要求指定世界、出生点锚、覆盖及立即保存，并检查地面和净空。多图必须明确目标图。
- 触发坐标为施工原点加全局偏移加相对坐标。`/th offset set X Y` 更新全局偏移。拉杆取右下角，冷却可选 `Player` 或 `Global`。区域使用脚底上方一像素、配置顺序和单次进入。指令仅使用本次访问的玩家身份，旧 `IgnorePerms` 不授予额外权限。
- 模板保护按世界 UUID 保存，编辑需要 `tilehelper.edit`，并继续检查其他保护。强制重建也不能覆盖外部保护、箱子、标牌或其他建筑。施工前保留世界检查点并写入 `pending`。出现未确认状态时应核对地图版本和备份，系统不会自动重贴。
