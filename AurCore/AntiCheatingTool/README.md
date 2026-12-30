# AntiCheatingTool

公开规则插件实现 `AurCore.API.IAntiCheatingTool`，契约为 `AurCore.AntiCheatingTool/1`。构建使用 .NET 10 和独立 SDK 中的 `AurCore.API.dll`。

```text
dotnet build AurCore.AntiCheatingTool.csproj -c Release -p:AurCoreApiPath=<SDK中的AurCore.API.dll绝对路径>
```

## 规则

- 保护区以出生点 X 和所选基准 Y 为中心，地上、地下使用独立半径。地表归地上，两侧和地下末格均包含在内。天空关闭时只保留地下部分。
- 区域限制、已有游戏权限和进度必须同时满足。常驻宿主负责识别角色与投射物、地图归属、保护区进出提示、计数及原生游戏效果。
- 丢物距离以像素计算。新掉落位置到角色中心加一帧速度后的距离达到配置格数乘以 16 时拦截。普通掉落更新不参与。
- 箱子上限为 0 时禁止打开，为 1 时先关再开，大于 1 时允许原生切换。当前箱才允许写入，关闭与个人储物保持可用。

## 使用

实例在 `Settings/AntiCheatingTool.json` 配置，缺省关闭玩法改动。配置版本为 2，可选独立的 `主城`、`生存`、`RPG` 段，各段独立取默认值。也可用顶层配置作为没有独立段的服型的配置。使用严格 JSON，省略注释。世界名留空时按每张图的出生点计算。

`启用弹幕召唤拦截` 控制保护区内的手动召唤、指定弹幕和召唤触发物。单独启用 `炸弹处理.启用` 时保护受影响的地形，正常战斗和原生掉落保留。普通误触不会踢出。远距离丢物的踢出仅在丢物检查及其违规计数都开启时生效。

玩家管理权限为 `ac.admin`，命令可用别名 `/anticheat`。管理权限不会授予召唤、弹幕或建造权限。

| 命令 | 用途 |
| --- | --- |
| `/ac help`、`/ac status` | 帮助、开关、范围和个人计数 |
| `/ac reload` | 重新读取并验证配置，失败保留运行值 |
| `/ac toggle nosummon` | 切换弹幕与召唤检查 |
| `/ac toggle antiflood` | 切换丢物距离检查 |
| `/ac toggle multichest` | 切换多箱保护 |
| `/ac zone test` | 查看自己的位置是否在保护区内 |
| `/ac zone radius 250` | 同时设置地上、地下半径 |
| `/ac zone depth 120` | 设置地下深度，0 表示关闭地下部分 |
| `/ac zone sky on`、`/ac zone sky off` | 开关天空至地表保护 |

运行时管理改动按服型保存，修改对应基础配置并重载后使用新配置。规则 DLL 只接收数值和布尔条件，不保留会话或游戏对象。
