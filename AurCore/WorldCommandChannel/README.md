# WorldCommandChannel

.NET 10 公开规则插件。程序集 `AurCore.WorldCommandChannel`，契约 `AurCore.WorldCommandChannel/1`，实现 `AurCore.API.IWorldCommandChannel`。编译只需公开 SDK 中的 `AurCore.API.dll` 和 .NET 基类库。

仅向已授权的本机管理后台提供按图选择与受限操作解析。插件输出目标掩码和枚举，不执行命令，不开网络端口。示例文件 `Settings/WorldCommandChannel.json` 如下。

```json
{"启用":false,"允许修改时间":false}
```

- `world list`、`world status 示例林`、`world command 2 players`、`world command #101 spawn`、`world command all time`。序号从 1 开始，按加载顺序排列。含空格的目标名用双引号包围。
- 显式允许修改时间后，可向单图申请 `time day`、`time noon`、`time night` 或 `time midnight`。用 `world result 编号` 查询执行结果。
- 指定世界的管理会话只能访问该图。没有任意控制台、脚本或玩家命令转发功能。
