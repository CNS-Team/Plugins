# Aurora.Plugins

CNS-Team 维护的公开 Terraria 服务器插件。先选服务器平台，再打开对应的解决方案。同名 DLL 不能跨平台替换。

| 平台 | 源码 | 构建入口 | 依赖 |
| --- | --- | --- | --- |
| TShock | [9 个项目](TShock/) | [TShock.slnx](TShock.slnx) | 官方 TShock 6.2.1 |
| UTSL | [16 个项目](UTSL/) | [Aurora.Plugins.slnx](Aurora.Plugins.slnx) | 对应版本的多世界运行库 |
| AurCore | [独立的 main 分支](https://github.com/CNS-Team/Aurora.Plugins/tree/main) | 该分支的 AurCore.slnx | 对应版本的 AurCore.API.dll |
| 旧版 TShock 参考 | [32 个历史工程](TShock/Reference/README.md) | [Reference.slnx](TShock/Reference/Reference.slnx) | 旧版编译依赖，单独输出 |

默认分支 `master` 维护 TShock 和 UTSL。要继续基于原目录结构开发，可以查看 [compat/legacy](https://github.com/CNS-Team/Aurora.Plugins/tree/compat/legacy) 快照。自研宿主使用 `main`，需要固定版本时请按宿主清单检出对应提交。

## 按功能查找

| 功能 | TShock | UTSL |
| --- | --- | --- |
| 公共接口 | [LazyAPI](TShock/LazyAPI/) | [LazyAPI](UTSL/LazyAPI/) |
| 进度礼包 | [ProgressBag](TShock/ProgressBag/) | [ProgressBag](UTSL/ProgressBag/) |
| 玩家奖励 | [PlayerReward](TShock/PlayerReward/) | [PlayerReward](UTSL/PlayerReward/) |
| 离线发放 | [CGive](TShock/CGive/) | [CGive](UTSL/CGive/) |
| 传送申请 | [TeleportRequest](TShock/TeleportRequest/) | [TeleportRequest](UTSL/TeleportRequest/) |
| 标牌与拉杆指令 | [CommandTool](TShock/CommandTool/) | [CommandTool](UTSL/CommandTool/) |
| 连锁挖矿 | [VeinMiner](TShock/VeinMiner/) | [VeinMiner](UTSL/VeinMiner/) |
| 行为保护 | [AntiCheatingTool](TShock/AntiCheatingTool/) | [AntiCheatingTool](UTSL/AntiCheatingTool/) |
| 维护与修复 | [FixTools](TShock/FixTools/) | [FixTools](UTSL/FixTools/) |
| 领地与物件放置 | — | [HouseRegion](UTSL/HouseRegion/) · [PlacementCompat](UTSL/PlacementCompat/) |
| 主城规则与建筑 | — | [PigeonCityPolicy](UTSL/PigeonCityPolicy/) · [TileHelper](UTSL/TileHelper/) |
| 世界路由及接缝 | — | [WorldSwitchRouter](UTSL/WorldSwitchRouter/) · [WorldCommandChannel](UTSL/UTSLServerPlugin/src/WorldCommandChannel/) · [EdgeStitch](UTSL/EdgeStitch/) |

## 构建和检查

使用 .NET 10 SDK，在仓库根目录执行。保留完整目录结构。部分项目共用源码、本地化文件和根目录的 `template.targets`。共享源码 [Shared](TShock/Shared/) 与编译期工具 [SourceGen](TShock/SourceGen/) 无需安装到服务器。

### TShock

解压 [官方 6.2.1 发行包](https://github.com/Pryaxis/TShock/releases/tag/v6.2.1)。`TShockRoot` 填写同时含有 `bin` 和 `ServerPlugins/TShockAPI.dll` 的目录。只需解压，无需启动服务。

```text
dotnet build TShock.slnx -c Release -p:TShockRoot="C:\SDK\TShock"
```

### UTSL

准备与目标服同版的隔离运行库，含 `lib`、`plugins/TShockAPI` 和所需依赖。两个参数指向同一目录。连锁挖矿规则测试可独立运行，物件放置测试参见 [PlacementCompat](UTSL/PlacementCompat/README.md)。

```text
dotnet build Aurora.Plugins.slnx -c Release -p:UtslRuntimeDir="C:\SDK\UTSL" -p:UtBase="C:\SDK\UTSL"
dotnet run --project UTSL/VeinMiner/tests/VeinMiner.Tests.csproj -c Release
```

CI 检查解决方案路径，构建官方 TShock 项目并测试连锁挖矿规则。完整 UTSL 构建需要本地运行库。发布前分别核对插件标识、依赖、目标宿主和配置格式。历史 Releases 保留原标签，请按标签对应的源码确认平台。

## 来源与协作

项目沿用原 Plugins 仓库的历史、作者和标签。公开插件来自原 Aurora.Plugins 的平台适配分支。旧版同名工程及 `cc004-patch-1` 的来源见[参考目录](TShock/Reference/README.md)。各项目保留原有许可与权利声明，包括 [LazyAPI](UTSL/LazyAPI/LICENSE)、[EdgeStitch](UTSL/EdgeStitch/LICENSE)、[UTSLServerPlugin](UTSL/UTSLServerPlugin/LICENSE) 和 [midiParser](TShock/Reference/MusicPlayer/midiParser/LICENSE.txt)。

- 请从分支或 fork 发起 PR。禁止直接推送到 `master`。
- 游戏状态操作留在服务器线程。除非处理面向非游戏客户端的网络操作（如 REST），请勿自行使用 `Task`、`Timer` 或 `Thread` 并行执行。
- 变量、成员、类名遵守原仓 C 语言标识符约定，使用英文命名。程序集名禁用 `ClassLibrary`，类名禁用 `TestPlugin`。
- 反馈问题请注明平台、版本、复现步骤并附脱敏日志。不要提交服务器目录、账号、访问凭据、数据库或玩家数据。
