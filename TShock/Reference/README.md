# 旧版 TShock 插件参考

这里保留 [Plugins 原 master](https://github.com/CNS-Team/Aurora.Plugins/tree/b0d2a35641457ad7128ca73c1cc80cccfff78f7f) 中 32 个独立工程和原有项目间的引用。目录中的 CustomPlayer、Dimensions、PChrome.RPG 和 TrProtocol 均来自原公开仓的历史实现。参考工程没有接入当前服务，编译成功也不代表适用于当前服务器。

从仓库根目录使用 .NET 10 SDK 编译。此方案使用本目录的 `template.targets` 和 `UnrealMultiple.TShock-Beta 6.0.0`。输出保留在 `TShock/Reference/out/`，不进入正式的 [TShock](../../TShock.slnx) 或 [UTSL](../../Aurora.Plugins.slnx) 解决方案。示例中的数据库和 REST 登录字段已清空。

```text
dotnet build TShock/Reference/Reference.slnx -c Release
```

## 目录索引

- [AsyncSocket](AsyncSocket/) · [Chameleon](Chameleon/) · [ChatSharing](ChatSharing/) · [Chrome.Title](Chrome.Title/)
- [CNSUniCore](CNSUniCore/) · [CustomPlayer](CustomPlayer/) · [Dimensions](Dimensions/) · [Invisibility](Invisibility/)
- [ItemMonitor](ItemMonitor/) · [LazyUtils](LazyUtils/) · [MusicPlayer](MusicPlayer/) · [NPCEnhancer](NPCEnhancer/)
- [NPCEventBan](NPCEventBan/) · [OnlineInfo](OnlineInfo/) · [PacketMonitor](PacketMonitor/) · [PChrome.AutoRevive](PChrome.AutoRevive/)
- [PChrome.Core](PChrome.Core/) · [PChrome.CustomPlayer](PChrome.CustomPlayer/) · [PChrome.DeathTimes](PChrome.DeathTimes/) · [PChrome.EventInjector](PChrome.EventInjector/)
- [PChrome.OnlineTime](PChrome.OnlineTime/) · [PChrome.PVP](PChrome.PVP/) · [PChrome.ProgressedShop](PChrome.ProgressedShop/) · [PChrome.Ranking](PChrome.Ranking/)
- [PChrome.RPG](PChrome.RPG/) · [PChrome.Shop](PChrome.Shop/) · [PiggyChest](PiggyChest/) · [PreloginChatFix](PreloginChatFix/)
- [RandomDrop](RandomDrop/) · [StatusTxtMgr](StatusTxtMgr/) · [SurvivalCrisis](SurvivalCrisis/) · [TrProtocol](TrProtocol/)

## 同名工程

以下三个项目各保留一套 TShock 适配和一套 UTSL 适配。旧版源文件可从对应提交查看。

| 项目 | TShock | UTSL | 迁移前 |
| --- | --- | --- | --- |
| CGive | [源码](../CGive/) | [源码](../../UTSL/CGive/) | [原版](https://github.com/CNS-Team/Aurora.Plugins/tree/b0d2a35641457ad7128ca73c1cc80cccfff78f7f/CGive) |
| CommandTool | [源码](../CommandTool/) | [源码](../../UTSL/CommandTool/) | [原版](https://github.com/CNS-Team/Aurora.Plugins/tree/b0d2a35641457ad7128ca73c1cc80cccfff78f7f/CommandTool) |
| PlayerReward | [源码](../PlayerReward/) | [源码](../../UTSL/PlayerReward/) | [原版](https://github.com/CNS-Team/Aurora.Plugins/tree/b0d2a35641457ad7128ca73c1cc80cccfff78f7f/PlayerReward) |

## cc004-patch-1

[补丁分支](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb) 的命令基类修复已由 [PR #64](https://github.com/CNS-Team/Aurora.Plugins/pull/64) 合入。现存文件为 [LazyUtils/Commands/CommandBase.cs](LazyUtils/Commands/CommandBase.cs)。原 master 后续移除的工程仍可按补丁提交浏览。

[AbandanTempleEnter](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/AbandanTempleEnter) · [Chrome.Deal](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/Chrome.Deal) · [Chrome.EntryCondition](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/Chrome.EntryCondition) · [Chrome.RPG](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/Chrome.RPG) · [Chrome.Shop](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/Chrome.Shop) · [Chrome.Task](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/Chrome.Task) · [DataSync](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/DataSync) · [History](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/History) · [Permabuff_V2](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/Permabuff_V2) · [ProgressRestrict](https://github.com/CNS-Team/Aurora.Plugins/tree/da3801c67aac674aa6d1ad988950a23281a961cb/ProgressRestrict)
