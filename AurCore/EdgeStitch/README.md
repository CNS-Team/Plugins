# EdgeStitch

.NET 10 公开规则插件。程序集 `AurCore.EdgeStitch`，契约 `AurCore.EdgeStitch/1`，实现 `AurCore.API.IEdgeStitch`。编译只需公开 SDK 中的 `AurCore.API.dll` 和 .NET 基类库。

世界链从西向东排列。规则把每侧边界限制在原生可达范围内，按角色碰撞箱接触判定。默认要求向外移动或按住对应方向。支持环链、相邻地图各自的陆地边界、零内缩防回弹、短时惯性和三图对岸选择。宿主负责核对身份、权限、地图和实体碰撞。

示例配置放在 `Settings/EdgeStitch.json`，请替换合成世界名后再启用。

```json
{"启用":false,"世界链":["示例林·西","示例林","示例林·东"],"仅朝外移动时触发":true,"落点内缩_格":1}
```

`/stitch status` 查看状态。`/stitch on|off|diag|reload` 需要 `edgestitch.admin`。跨图海螺另需原生物品事件和 `aurgame.tp.magicconch`。本插件不执行世界转换、持久化或网络操作。
