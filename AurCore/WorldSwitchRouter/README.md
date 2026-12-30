# WorldSwitchRouter

.NET 10 公开规则插件。程序集 `AurCore.WorldSwitchRouter`，契约 `AurCore.WorldSwitchRouter/1`，实现 `AurCore.API.IWorldSwitchRouter`。编译只需公开 SDK 中的 `AurCore.API.dll` 和 .NET 基类库。

- `/go 世界名` 按本服已加载世界全名选择，允许名称中有空格。
- `/1`、`/西`、`/2`、`/中`、`/3`、`/东` 和 `/go 方向` 按显式三图链选择。无链配置时优先识别同名主图及带 `·西`、`·东` 后缀的侧图。普通三图按加载顺序，单图只认中图。
- `/主城`、`/家`、`/return` 返回中图出生点。初始默认世界按全名或从 1 起的加载序号选择，与方向顺序分开。

示例文件 `Settings/WorldSwitchRouter.json` 如下。

```json
{"启用":false,"默认世界":"示例林","切换模式":"signal-only","发世界切换帧":false,"待定目标有效期秒":120}
```

请先替换示例名。重连模式需要宿主提供已确认角色与新会话，并在有效期内消费一次。未知目标不转发到外部服务。
