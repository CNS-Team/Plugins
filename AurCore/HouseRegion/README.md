# HouseRegion

适用于 AurCore 的房屋规则插件。入口为 `AurCore.HouseRegion.HouseRegionPlugin`，实现 `IHouseRegion`，契约为 `AurCore.HouseRegion/1`。使用 .NET 10 和 AurCore.API。插件只判断圈地、成员权限和回家选择，地图、传送、角色与存盘由宿主处理。

## 使用

1. 在开放房屋的地图登录角色，输入 `/h c 1`，靠近并敲击第一个角。用 `/h c 2` 同样选择对角。选点不会挖掉方块。输入 `/h clear` 可清除选点。
2. 输入 `/h add 小屋`。宽、高各 10～120 格，两个端点都计入。每位房主在本实例各图合计最多 3 处。屋名限 1～18 个字母、数字、汉字、下划线或连字符，忽略大小写，保留 `1`、`2` 和 `clear`。避开地图边缘、保留区域和其他房屋。
3. 站在屋内安全地面输入 `/h settp 小屋`。输入 `/h tp` 时，只有一座自建房会直接申请回家，多座会列出选择。成员和访客须用 `/h tp 小屋` 按访问权申请。目的地不安全或权限变更时可能取消，请以到达回执为准。

| 操作 | 命令 |
| --- | --- |
| 查看帮助、可访问房屋和房屋详情 | `/h help`、`/h list [页码]`、`/h info [屋名]` |
| 敲击查询所在房屋 | `/h name` |
| 添加或移除成员 | `/h adduser "North Star" 小屋`、`/h deluser "North Star" 小屋` |
| 添加或移除共有者 | `/h addowner 玩家 小屋`、`/h delowner 玩家 小屋` |
| 开放或关闭访客传送 | `/h 传送 小屋 1`、`/h 传送 小屋 0` |
| 重选两个角后重划，清除旧落点 | `/h redefine 小屋` |
| 撤除保护并保留建筑 | `/h delete 小屋 确认` |

`/house` 与 `/h` 等价。成员名按唯一角色全名查找，允许离线角色。含空格的名字请用英文双引号。共有者可以管理普通成员并设置落点。成员可以在屋内建造和使用箱子，仍受全局建造限制。公开传送仅开放到访。房主可指定共有者、重划或删除自己的房屋。管理员权限为 `house.admin`，重划仍限原房主。

## 配置与构建

宿主设置文件 `Settings/HouseRegion.json` 默认关闭。启用仅适用于生存和 RPG。空的 `Worlds` 指当前实例全部地图，也可列出允许的正整数地图编号。`Permission` 和 `Group` 可按需附加，`DirectOnly` 设为 true 时只匹配直属组。

```json
{
  "Enabled": false,
  "Worlds": [],
  "Permission": null,
  "Group": null,
  "DirectOnly": false
}
```

在插件目录内使用已提供的 SDK 构建。

```text
dotnet build AurCore.HouseRegion.csproj -c Release -p:AurCoreApiPath=<AurCore.API.dll 的绝对路径>
```
