# Aurora.Plugins

CNS-Team 维护的公开独立插件。按平台选择工程。不同平台的同名 DLL 不可互换。

## AurCore

使用 .NET 10 SDK 和 AurCore 0.2.0 配套的 `AurCore.API.dll`。在仓库根目录构建，传入 API 的绝对路径。无需旧服目录。

~~~text
dotnet build AurCore.slnx -c Release -p:AurCoreApiPath="C:\SDK\AurCore.API.dll"
dotnet AurCore/TeleportRequest/tests/bin/Release/net10.0/TeleportRequest.Tests.dll
~~~

- [WorldInfo](AurCore/WorldInfo/) 提供 `/世界` 与切图完成提示。分别检查 `aurcore.world.info` 和额外的 `aurcore.world.arrival`。
- [TeleportRequest](AurCore/TeleportRequest/) 提供 `/tpa`、`/tpahere`、回复及自动处理规则。宿主负责玩家会话、授权、计时与实际传送。

- [HouseRegion](AurCore/HouseRegion/) 和 [VeinMiner](AurCore/VeinMiner/) 提供房屋保护、回家与连锁采矿规则。
- [EdgeStitch](AurCore/EdgeStitch/)、[WorldSwitchRouter](AurCore/WorldSwitchRouter/) 和 [WorldCommandChannel](AurCore/WorldCommandChannel/) 提供接缝、地图选择与分图控制规则。
- [CGive](AurCore/CGive/)、[ProgressBag](AurCore/ProgressBag/) 和 [PlayerReward](AurCore/PlayerReward/) 提供离线发放、进度礼包和赞助礼包规则。
- [PigeonCityPolicy](AurCore/PigeonCityPolicy/)、[CommandTool](AurCore/CommandTool/) 和 [TileHelper](AurCore/TileHelper/) 提供主城、交互指令与建筑模板规则。
- [AntiCheatingTool](AurCore/AntiCheatingTool/) 和 [FixTools](AurCore/FixTools/) 提供行为校验及备份维护规则。

15 个规则项目各输出一个 DLL。构建输出和程序集标识保留 `AurCore.` 前缀。宿主按清单安装时恢复原文件名，14 个独立插件放在 `Plugins/`，例如 `Plugins/HouseRegion.dll`。FixTools 的安装路径为 `Plugins/Core/FixTools.dll`，其源码仍在本库。

宿主负责存档、事件、访问校验和事务。只有已登记且契约匹配的规则支持预检换版。先确认实例和候选摘要，再执行切换。切勿覆盖活动 DLL。帮助由指令核心提供，使用 `/help`、`/帮助`、`/?` 或 `/helpplus`。

## UTSL 与 TShock

| 功能 | [UTSL](UTSL/) | [TShock](TShock/) |
|---|---|---|
| 共享接口 | LazyAPI | LazyAPI |
| 世界路由、指令及接缝 | WorldSwitchRouter、WorldCommandChannel、EdgeStitch | — |
| 礼包与离线发放 | ProgressBag、PlayerReward、CGive | ProgressBag、PlayerReward、CGive |
| 房屋领地 | HouseRegion | — |
| TPA 传送申请 | TeleportRequest | TeleportRequest |
| 物件放置、主城交互和出生区 | PlacementCompat、PigeonCityPolicy、TileHelper | — |
| 标牌与拉杆、连锁挖矿 | CommandTool、VeinMiner | CommandTool、VeinMiner |
| 行为保护、世界修复 | AntiCheatingTool、FixTools | AntiCheatingTool、FixTools |

### 构建

使用 .NET 10 SDK。UTSL 需要带 lib、plugins/TShockAPI 及插件依赖的隔离运行目录。TShock 需要官方 6.2.1 的 bin 和 ServerPlugins。两个解决方案独立构建。保留整个仓库路径，部分项目共享配置类型和本地化文件。

~~~text
dotnet build Aurora.Plugins.slnx -c Release -p:UtslRuntimeDir=<UTSL运行目录> -p:UtBase=<同一目录>
dotnet build TShock.slnx -c Release -p:TShockRoot=<TShock运行目录>
dotnet run --project UTSL/VeinMiner/tests/VeinMiner.Tests.csproj -c Release
~~~

SourceGen 只在编译期使用。Shared 提供共享源码。不要把两者当成插件安装。更新前核对宿主、依赖、配置格式和插件的热重载能力。

## 来源

从 PigeonPlugins 的在用项目整理，保留原作者、插件标识和平台适配。许可证见 [LazyAPI](UTSL/LazyAPI/LICENSE)、[EdgeStitch](UTSL/EdgeStitch/LICENSE) 和 [UTSLServerPlugin](UTSL/UTSLServerPlugin/LICENSE)。其他文件沿用各自的权利声明。公开源码不改变上游授权范围。

提交问题时请附平台、版本、最短复现步骤和已脱敏的错误信息。请勿上传服务器配置、账号、数据库或访问凭据。
