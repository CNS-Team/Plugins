# CGive

离线命令投递规则插件。程序集 `AurCore.CGive`，入口 `AurCore.CGive.CGivePlugin`，实现独立 SDK 的 `ICGive`，契约 `AurCore.CGive/1`。

- 玩家管理命令要求 `cgive.admin`。使用 `/cgive add 执行者 目标 命令`、`/cgive list [页码]`、`/cgive del 编号`、`/cgive reset`。
- 目标为角色名或 `-1` 全员，命令中用单独的 `{name}` 参数代入登录角色。含空格的名称可用双引号。由宿主按允许的命令名和原执行者权限静默执行。
- 0.3.0 的命令范围为 `·give {name} 物品编号 数量 [前缀]` 与 `·firework {name}`，分别需要加入实例允许列表。全员单必须用 `{name}`，个人单也可在目标位填对应角色名。玩家给物还需 `aurgame.item.give`。物品上限和适用前缀由引擎复核。
- 个人单按目标角色核销，全员单按任务和角色分别核销。玩家执行者离线时等待其返回。Server 需单独启用。
- 已保存和已排队都不能证明执行完成。未确认流水只查回执，删除或重置任务保留历史记录。

默认关闭。实例配置位于 `Settings/CGive.json`。规则 DLL 只引用 `AurCore.API.dll` 和基础类库。
