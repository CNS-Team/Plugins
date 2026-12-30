# PigeonCityPolicy

主城服的地图环境与访客交互规则。入口为 `AurCore.PigeonCityPolicy.PigeonCityPolicy`，契约为 `AurCore.PigeonCityPolicy/1`。只引用 `AurCore.API.dll`。规则无会话状态，宿主负责判断服型、地图、访问及权限。

将配置放入实例 `Settings/PigeonCityPolicy.json`。缺少文件或 `Enabled=false` 时停用。最小示例如下。

```json
{"Enabled":false,"World":"Example","Worlds":["Annex"],"RestrictInteractions":true,"DaySeconds":21600}
```

- `World` 指定主图，`Worlds` 可追加其他图。兼容旧键「主世界」「适用世界」「限制交互」。使用唯一地图名、文件名或世界编号。生存和 RPG 不套用主城规则。
- 时间按白天起点 04:30 后的秒数填写，范围 0 到 53999。默认 21600 对应 10:30。原版计时、城镇 NPC 更新保留。清除雨、史莱姆雨、大风、沙尘暴、入侵、血月与日食，限制自然刷怪、陨石和爆炸改图。
- 限制交互时，普通访客不能操作原版门、开关、标牌、开箱及快速堆叠。已绑定的指令仍按其自身权限判断。管理交互要求 `aurgame.admin.antibuild`，门还需通过目标建造检查。旅途刷怪倍率需要 `aurgame.journey.setspawnrate`。
- `/citysave` 需要 `aurgame.world.save`，仅接受当前主城图。本机后台的 `citysave` 可使用默认主图。收到排队提示后须等待保存版本回执。
