# PlacementCompat 1.0.0

适用于 UTSL 的 OTAPI 多世界放置回调。生成的 PlacementHook.hook 增加了 RootContext，CanPlace 和 Place 仍按六个参数调用旧委托。插件只对匹配的调用点传入当前世界。权限、物资、容器登记、拆除和掉落仍由原有流程处理。

使用 .NET 10 和目标引擎的 lib 目录构建。管理器导入单个 PlacementCompat.dll。支持在线安装和热重载。切换引擎时，先在隔离环境验证。引擎原生修复后，停用插件并单独测试放置。

## 隔离验证

准备同版运行环境副本，把刚构建的 DLL 放入副本的 plugins 目录。从本目录运行以下命令。第二个命令的两个路径都指向同一副本。

```text
dotnet build PlacementCompat.csproj -c Release -p:UtslReferenceDir=D:\isolated\lib
dotnet run --project tests/WorldCheck.csproj -c Release -p:RuntimeDir=D:\isolated -- D:\isolated
```

测试只在内存创建世界。覆盖 34、31、34 数据包，普通箱、梳妆台、第二类箱子，同位置重复放置，非空保护，空箱拆除，支撑与占用校验，跨世界隔离，329 版容器存档段读写和插件重新激活。不会连接生产服务器。真实客户端和领地事件链另验。
