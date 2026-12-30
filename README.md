# Aurora.Plugins

CNS-Team 维护的公开独立插件。`main` 只维护 AurCore 版本。

## AurCore

使用 .NET 10 SDK 和 AurCore 0.3.0 发行包内的 `AurCore.API.dll`。在仓库根目录构建，传入 API 的绝对路径。只需 SDK，无需服务器工作目录。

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

规则实现按 LF 保存，宿主构建会校验每个文件的 SHA256。修改实现后，同步更新服务端的源码校验值和版本清单，再执行整包回归。

其他平台的历史工程保留在本仓的 `compat/legacy` 分支。
