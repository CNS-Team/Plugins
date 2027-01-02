# 跨世界传送与箱子回归

在 .NET 10 的本机隔离目录运行。测试项目从单独的运行包解析 OTAPI、LazyAPI、TShockAPI 和依赖。插件项目排除 tests 目录。

- `../AntiCheatingTool/tests/ChestCheck.csproj` 检查单箱上限、换图残留、占用、个人仓库和关箱。构建时传入 `RuntimeDir` 和 `AntiCheatingToolPath`，运行时只传入隔离运行目录。
- `tests/MapCheck/MapCheck.csproj` 构建时传入 `RuntimeDir`、`GuardPath` 和 `RouterPath`。运行时依次传入隔离运行目录、v329 大世界副本路径。末尾加 `--sections-only` 可跳过箱子，供不开放公共箱的地图使用。按出生点裁剪首批区块，分别执行预热和 21 对交替计时，用原版 Ionic 解压比对图格与元数据。箱子走单箱检查、TShock 距离与区域判定及原版开关，不存档，不取物。测试不含真实网络、账号登录和第三方领地插件。
- `tests/Handoff/Handoff.csproj` 构建时传入 `RuntimeDir`。运行时依次传入含旧版插件的隔离目录、包含 `AntiCheatingTool.json` 与路由 `settings.json` 副本的目录、两个候选 DLL 的完整路径。仅修改临时副本，检查准备、激活、失败回退和释放。配置样例不含玩家数据。

以上路径参数均用绝对路径。MapCheck 默认从 `RuntimeDir/plugins` 加载新版插件，Handoff 从另一个加载上下文引入候选。地图、运行包、真实配置和测试产物不入库。
