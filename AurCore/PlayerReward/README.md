# PlayerReward

五档赞助礼包规则插件。程序集 `AurCore.PlayerReward`，入口 `AurCore.PlayerReward.PlayerRewardPlugin`，实现独立 SDK 的 `IPlayerReward`，契约 `AurCore.PlayerReward/1`。

- `/赞助礼包` 或 `/sr list` 查看，`/赞助礼包 领取 [编号]` 或 `/sr get [编号]` 领取，`/赞助礼包 补领` 或 `/sr pending` 领取历史余量和已登记礼包的复活币差额。
- 萤火、银辉、金曜、星冕、苍穹兼容会员、流银、流金、流星、流尊的历史记录。仅实时有效的直接资格生效。困难包可按配置替换普通包。
- 生存结算金币，RPG 结算经验。普通和困难阶段独立累计，额度不足时保留余量。前四档共享复活币按阶段补差，流尊有效时停发新币。
- 宿主校验服务器角色、背包、物品和有效期，持久化领取与入账回执。赞助包仅允许无前缀物品，不附加命令。

默认关闭。实例配置位于 `Settings/PlayerReward.json`。规则 DLL 只引用 `AurCore.API.dll` 和基础类库。
