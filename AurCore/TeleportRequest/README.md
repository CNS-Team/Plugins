# TeleportRequest 1.0.0

面向 .NET 10 的无状态传送请求规则。入口为 `AurCore.TeleportRequest.TeleportRequestPlugin`，实现 `ITeleportRequest`，契约值为 `AurCore.TeleportRequest/1`。

## 构建与测试

使用 .NET 10 SDK 和包含 `ITeleportRequest` 的 AurCore 0.3.0 SDK。将示例路径替换成所配 `AurCore.API.dll` 的绝对路径。

```text
dotnet build AurCore.TeleportRequest.csproj -c Release -p:AurCoreApiPath="C:\SDK\AurCore.API.dll"
dotnet run --project tests/TeleportRequest.Tests.csproj -c Release -p:AurCoreApiPath="C:\SDK\AurCore.API.dll"
```

产品只有 `TeleportRequest.cs` 参与编译，输出 `bin/Release/net10.0/AurCore.TeleportRequest.dll`。测试使用独立控制台程序，任一断言失败时返回非零退出码。

## 调用约定

`Parse` 接收去掉前缀的完整命令名，忽略大小写。带前缀、附带参数或未知命令返回 `None`。

| 命令名 | 结果 | 含义 |
|---|---|---|
| `tpa` | `Send` | A 请求去 B 所在位置 |
| `tpahere` | `Here` | A 邀请 B 来 A 所在位置 |
| `接受tp`、`atp` | `Accept` | 接受来件 |
| `拒绝tp`、`dtp` | `Deny` | 拒绝来件 |
| `自动接受tp`、`autoaccept` | `AutoAccept` | 切换自动接受 |
| `自动拒绝tp`、`autodeny` | `AutoDeny` | 切换自动拒绝 |
| `tpallow` | `ToggleBlock` | 切换是否允许他人发起传送 |

- `Decide(allowed, preference, privileged)` 的 `allowed` 是 B 的传送开关。仅在调用方已核实 A 的独立覆盖权时传 `privileged=true`，此时返回 `Automatic`。否则关停或自动拒绝返回 `Refuse`，允许且自动接受返回 `Automatic`，允许且手动返回 `Ask`。
- `Toggle(previous, accept)` 中 `true` 选择自动接受，`false` 选择自动拒绝。重复选择恢复手动，选择相反模式保留原值。
- `Schedule(now, seconds, count)` 使用非负单调毫秒，间隔为 1–86400 秒，次数为 0–86400。`Next` 为第一个间隔的末尾，`Expires` 为第 `count + 1` 个间隔的末尾。次数为零时先判超时。越界抛 `ArgumentOutOfRangeException`，时间戳溢出抛 `OverflowException`。
- `Reminder` 给 B，`Sent` 给 A。`Completed(other, here, recipient)` 的 `other` 是对方名字。`here` 表示邀请 B 前来，`recipient` 表示当前读者为原收件人 B。文案仅供单行显示，玩家名中的格式标记和换行会被替换，不能用于身份判断。

```csharp
using AurCore.API;
using AurCore.TeleportRequest;

ITeleportRequest rules = new TeleportRequestPlugin();
var timing = rules.Schedule(0, 3, 3); // 间隔 3000，首次提醒 3000，到期 12000
var route = rules.Decide(true, TeleportPreference.Manual, false); // Ask
string toB = rules.Reminder("甲", here: true);
// 确认到达后才生成双方的完成提示
string toA = rules.Completed("乙", here: true, recipient: false);
string toMover = rules.Completed("甲", here: true, recipient: true);
```

调用方负责保管会话、权限、请求和计时状态，执行前重新校验双方身份和授权，确认移动完成后再通知双方。若前一条通知仍可能出现在聊天中，宿主为新请求生成独立编号，调用 `Reminder` 时传入该编号，按提示使用 `/atp 编号` 或 `/dtp 编号`。

## 配套宿主

发起需 `tprequest.tpat`，接受与拒绝需 `tprequest.gettpr`，切换自动处理需 `tprequest.tpauto`，切换接收开关需 `aurgame.tp.block`。普通发起权不包含覆盖权。玩家可在 `/帮助` 中查看自己能用的指令。

宿主的 `tpconfig.json` 可填写以下字段。默认每 3 秒提醒一次，发出 3 次提醒，下个间隔结束时超时。跨图需开启开关，且两个世界编号在同一个互通组中。空组列表只允许同图。示例编号需替换为自己的世界编号。

~~~json
{
  "间隔秒数": 3,
  "超时次数": 3,
  "允许跨图传送请求": true,
  "互通世界组": [[101, 102]]
}
~~~

等待回复或移动确认期间，宿主暂缓该模块换版。允许换版后重新预检。切勿重发已生效的传送。
