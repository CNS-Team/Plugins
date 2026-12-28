using System.Collections.Immutable;
using EdgeStitch.Config;
using EdgeStitch.Core;
using TrProtocol.NetPackets;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Plugins;
using UnifierTSL.Servers;

namespace EdgeStitch;

/// <summary>
/// EdgeStitch —— 多世界边缘无缝拼接（UTSL 版）。
///
/// 让玩家走到世界边缘时自动进入相邻世界的对应边缘，从而把多个同尺寸世界
/// 「拼」成一张连续的大地图。仍是一次真实的内切握手，真实客户端的延迟和
/// 渲染需要另行实测；本地组件通过不代表零卡顿或生产E2E通过。
///
/// 依赖的 UTSL 能力：
///   - UnifiedServerCoordinator.TransferPlayerToServer(byte plr, ServerContext to)
///     （plr 是客户端索引；必须在源世界的 update 线程上调用）
/// </summary>
[PluginMetadata("EdgeStitch", "1.8.0", "Pigeon-X / 星梦", "边界换乘、跨图落点、海螺、三图时间天气和通关同步")]
public sealed class EdgeStitchPlugin : BasePlugin, UnifierTSL.Plugins.ILiveFeatureOwner
{
    UnifierTSL.Plugins.LiveFeature UnifierTSL.Plugins.ILiveFeatureOwner.Feature => UtslFeatures.Feature.Slot;
    private readonly EdgeTransferManager _manager = new();
    private readonly WorldSync _sync = new();
    private SurvivalHooks? _survival;
    private SharedUnlocks? _unlocks;
    private SyncPulse? _pulse;
    private string _configPath = "";

    public override int InitializationOrder => TShock.Order + 1;

    public override async Task InitializeAsync(
        IPluginConfigRegistrar configRegistrar,
        ImmutableArray<PluginInitInfo> priorInitializations,
        CancellationToken cancellationToken = default)
    {
        foreach (PluginInitInfo initInfo in priorInitializations)
        {
            if (initInfo.Plugin.Name == "TShock")
            {
                await initInfo.InitializationTask;
            }
        }

        _configPath = Path.Combine(configRegistrar.Directory, "EdgeStitch.json");
        _manager.Config = EdgeStitchConfig.Load(_configPath);
        WorldTravel.Current = _manager;
        // TShock validates held item and permissions at Low before this handler.
        NetPacketHandler.Register<TeleportationPotion>(WorldTravel.OnItem, HandlerPriority.Lower);

        if (_manager.Config.Survival)
        {
            _survival = new SurvivalHooks(_sync, _manager);
            WorldTeleport.Provider = _manager;
        }
        else _unlocks = new SharedUnlocks(_sync, _manager);
        _pulse = new SyncPulse(_manager, _sync);
        UnifierApi.EventHub.Game.PostUpdate.Register(OnPostUpdate, HandlerPriority.Normal);
        UnifierApi.EventHub.Coordinator.PostServerTransfer.Register(OnPostServerTransfer, HandlerPriority.VeryHigh);
        UnifierApi.EventHub.Netplay.LeaveEvent.Register(OnServerLeave, HandlerPriority.Normal);
        NetPacketHandler.Register<SpawnPlayer>(OnSpawnPacket, HandlerPriority.Highest);
        NetPacketHandler.Register<PlayerControls>(OnPlayerControls, HandlerPriority.Highest);
        Commands.ChatCommands.Add(new Command("", StitchCommand, "stitch"));

        foreach (string warn in _manager.Validate(includeRuntime: false))
        {
            TShock.Log.Warning("[EdgeStitch] 配置自检: " + warn);
        }

        TShock.Log.Info($"[EdgeStitch] 已加载，世界链: {string.Join(" — ", _manager.Config.WorldChain)}"
            + $"（环={_manager.Config.Loop}，边缘带={_manager.Config.EdgeBandTiles}格，冷却={_manager.Config.CooldownMs}ms）");
    }

    public override ValueTask DisposeAsync(bool disposing)
    {
        if (disposing)
        {
            UnifierApi.EventHub.Game.PostUpdate.UnRegister(OnPostUpdate);
            NetPacketHandler.UnRegister<TeleportationPotion>(WorldTravel.OnItem);
            if (ReferenceEquals(WorldTravel.Current, _manager))
            {
                WorldTravel.Current = null;
                WorldTravel.Admission = null;
            }
            if (ReferenceEquals(WorldTeleport.Provider, _manager)) WorldTeleport.Provider = null;
            _manager.Stop();
            _pulse?.Dispose();
            _survival?.Dispose();
            _unlocks?.Dispose();
            UnifierApi.EventHub.Coordinator.PostServerTransfer.UnRegister(OnPostServerTransfer);
            UnifierApi.EventHub.Netplay.LeaveEvent.UnRegister(OnServerLeave);
            NetPacketHandler.UnRegister<SpawnPlayer>(OnSpawnPacket);
            NetPacketHandler.UnRegister<PlayerControls>(OnPlayerControls);
            System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
            Commands.ChatCommands.RemoveAll(c => c.CommandDelegate.Method?.DeclaringType?.Assembly == asm);
        }
        return ValueTask.CompletedTask;
    }

    private void OnPostUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        var server = args.Content.Server;
        _manager.OnPostUpdate(server);
    }

    private void OnPostServerTransfer(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> args)
        => _manager.OnPostServerTransfer(ref args);

    private void OnSpawnPacket(ref ReceivePacketEvent<SpawnPlayer> args)
        => _manager.OnSpawnPacket(ref args);

    private void OnPlayerControls(ref ReceivePacketEvent<PlayerControls> args)
        => _manager.OnPlayerControls(ref args);


    private void OnServerLeave(ref ReadonlyNoCancelEventArgs<LeaveEvent> args)
        => _manager.ClearPlayer(args.Content.Who);

    /// <summary>/stitch [status|reload|on|off|diag]</summary>
    private void StitchCommand(CommandArgs args)
    {
        string sub = args.Parameters.Count > 0 ? args.Parameters[0].ToLowerInvariant() : "status";
        bool admin = args.Player is null || args.Player.HasPermission("edgestitch.admin");

        switch (sub)
        {
            case "reload":
                if (!admin) { Reply(args, "[EdgeStitch] 没有权限。"); return; }
                try { _manager.Config = EdgeStitchConfig.Load(_configPath, _manager.Config); }
                catch (InvalidDataException ex) { Reply(args, "[EdgeStitch] " + ex.Message); break; }
                Reply(args, $"[EdgeStitch] 已重载配置（{string.Join(" — ", _manager.Config.WorldChain)}）");
                List<string> warns = _manager.Validate();
                if (warns.Count == 0) { Reply(args, "[EdgeStitch] 自检通过"); }
                else { foreach (string w in warns) { Reply(args, "[EdgeStitch] ⚠ " + w); } }
                break;
            case "on":
            case "off":
                if (!admin) { Reply(args, "[EdgeStitch] 没有权限。"); return; }
                if (sub == "off" && _manager.Config.Survival) { Reply(args, "生存服的进度与准入保护不能在线停用，请停服调整模式。"); break; }
                _manager.Config.Enabled = sub == "on";
                TrySave(args);
                Reply(args, $"[EdgeStitch] 换乘已{(sub == "on" ? "开启" : "关闭")}");
                break;
            case "diag":
                if (!admin) { Reply(args, "[EdgeStitch] 没有权限。"); return; }
                _manager.Config.DiagnosticLog = !_manager.Config.DiagnosticLog;
                TrySave(args);
                Reply(args, $"[EdgeStitch] 诊断日志已{(_manager.Config.DiagnosticLog ? "开启" : "关闭")}");
                break;
            case "status":
            default:
                Reply(args, "[EdgeStitch] 生存模式 " + _manager.Config.Mode);
                foreach (string line in _manager.Describe()) { Reply(args, "[EdgeStitch] " + line); }
                break;
        }
    }

    private void TrySave(CommandArgs args)
    {
        try { _manager.Config.Save(_configPath); }
        catch (Exception ex)
        {
            TShock.Log.Warning("[EdgeStitch] 保存配置失败: " + ex.Message);
            Reply(args, "[EdgeStitch] 保存配置失败（本次仅内存生效）: " + ex.Message);
        }
    }

    private static void Reply(CommandArgs args, string text)
    {
        if (args.Player is not null) { args.Player.SendInfoMessage(text); }
        else { TShock.Log.Info(text); }
    }
}
