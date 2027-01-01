using System.Collections.Immutable;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;
using TShockAPI;
using TShockAPI.Hooks;
using UnifierTSL.PluginService;
using UnifierTSL.Plugins;

namespace TeleportRequest;

[PluginMetadata("TeleportRequest", "1.2.1", "MarioE, Dr.Toxic, 肝帝熙恩", "传送前需要被传送者接受或拒绝请求")]
public sealed partial class TeleportRequestPlugin : BasePlugin
{
    // A reused slot must never inherit another player's automatic consent.
    private const string PreferenceKey = "TeleportRequest.Preference.v1";
    private static int Preference(TSPlayer player)
    {
        var entry = player.GetData<Tuple<object, int>>(PreferenceKey);
        return player.IsLoggedIn && entry != null && ReferenceEquals(entry.Item1, player.Account) ? entry.Item2 : 0;
    }
    private sealed record Request(TSPlayer Sender, TSPlayer Target,
        bool Here, long Interval, long Expires)
    {
        public long Next;
        public WorldVisit From { get; } = new(Sender);
        public WorldVisit To { get; } = new(Target);
        public bool Current => From.Current && To.Current;
    }

    private volatile bool _running;
    private readonly object _gate = new();
    private readonly Dictionary<int, Request> _incoming = new();
    private readonly Dictionary<ServerContext, long> _poll = new();
    private int _inFlight;
    private sealed class RequestConfig : Config
    {
        [Newtonsoft.Json.JsonProperty("允许跨图传送请求")]
        public bool CrossWorld = true;
    }

    private volatile RequestConfig _config = new();

    private bool Linked(ServerContext? source, ServerContext? target) =>
        (_config.CrossWorld || ReferenceEquals(source, target)) && WorldTeleport.Linked(source, target);

    internal static string ConfigPath => Path.Combine(TShock.SavePath, "tpconfig.json");

    public override Task InitializeAsync(
        IPluginConfigRegistrar configRegistrar,
        ImmutableArray<PluginInitInfo> priorInitializations,
        CancellationToken cancellationToken = default)
    {

        LoadConfig(create: true);
        Attach();
        return Task.CompletedTask;
    }

    private void Attach()
    {
        if (_running) return;
        _running = true;
        RegisterCommands();
        UnifierApi.EventHub.Netplay.SocketResetEvent.Register(OnReset, HandlerPriority.Normal);

        UnifierApi.EventHub.Coordinator.PostServerTransfer.Register(OnTransfer, HandlerPriority.Normal);
        PlayerHooks.PlayerLogout += OnPlayerLogout;
        GeneralHooks.ReloadEvent += OnReload;

        UnifierApi.EventHub.Game.PostUpdate.Register(OnUpdate, HandlerPriority.Normal);

        TShock.Log.Info("[TeleportRequest] UnifierTSL 版已加载。");
    }

    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
        => Detach(checkBusy: true);

    private Task Detach(bool checkBusy)
    {
        lock (_gate)
        {
            if (!_running) return Task.CompletedTask;
            // A command can start between export and commit. Reject before removing any hooks.
            if (checkBusy && !CanSwitch()) throw new InvalidOperationException(Busy);
            _running = false;
        }
        UnifierApi.EventHub.Netplay.SocketResetEvent.UnRegister(OnReset);
        UnifierApi.EventHub.Coordinator.PostServerTransfer.UnRegister(OnTransfer);
        PlayerHooks.PlayerLogout -= OnPlayerLogout;
        GeneralHooks.ReloadEvent -= OnReload;

        UnifierApi.EventHub.Game.PostUpdate.UnRegister(OnUpdate);
        PublishCommands([]);
        lock (_gate) { _incoming.Clear(); _poll.Clear(); }

        return Task.CompletedTask;
    }

    public override ValueTask DisposeAsync(bool disposing) =>
        disposing ? new ValueTask(Detach(checkBusy: false)) : ValueTask.CompletedTask;

    private void RegisterCommands()
    {
        PublishCommands([
            new Command("tprequest.gettpr", TPAccept, "接受tp", "atp")
            {
                AllowServer = false,
                HelpText = "接受传送请求。"
            },
            new Command("tprequest.tpauto", TPAutoDeny, "自动拒绝tp", "autodeny")
            {
                AllowServer = false,
                HelpText = "自动拒绝所有人的传送请求。"
            },
            new Command("tprequest.tpauto", TPAutoAccept, "自动接受tp", "autoaccept")
            {
                AllowServer = false,
                HelpText = "自动接受所有人的传送请求。"
            },
            new Command("tprequest.gettpr", TPDeny, "拒绝tp", "dtp")
            {
                AllowServer = false,
                HelpText = "拒绝传送请求。"
            },
            new Command("tprequest.tpat", TPAHere, "tpahere")
            {
                AllowServer = false,
                HelpText = "发出把指定玩家传送到你当前位置的请求。"
            },
            new Command("tprequest.tpat", TPA, "tpa")
            {
                AllowServer = false,
                HelpText = "发出传送到指定玩家当前位置的请求。"
            },
        ]);
    }

    private void PublishCommands(Command[] commands)
    {
        while (true)
        {
            var old = Volatile.Read(ref Commands.ChatCommands);
            var next = old.Where(c => !ReferenceEquals(c.CommandDelegate.Target, this)).ToList();
            next.AddRange(commands);
            if (ReferenceEquals(Interlocked.CompareExchange(ref Commands.ChatCommands, next, old), old)) return;
        }
    }

    private void OnUpdate(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        var world = args.Content.Server;
        long now = Environment.TickCount64;
        List<Request>? due = null;
        lock (_gate)
        {
            if (!_running || _incoming.Count == 0 || _poll.GetValueOrDefault(world) > now) return;
            _poll[world] = now + 100;
            foreach (var r in _incoming.Values)
            {
                if (!ReferenceEquals(r.To.World, world) || r.Next > now) continue;
                r.Next = Math.Min(r.Expires, now + r.Interval);
                (due ??= new()).Add(r);
            }
        }
        if (due == null) return;
        foreach (var r in due)
        {
            lock (_gate)
            {
                if (!ReferenceEquals(_incoming.GetValueOrDefault(r.Target.Index), r)) continue;
                if (!r.Current) { _incoming.Remove(r.Target.Index); continue; }
                if (now >= r.Expires) _incoming.Remove(r.Target.Index);
            }
            if (now >= r.Expires)
            {
                r.Sender.SendErrorMessage("传送请求已超时。");
                r.Target.SendInfoMessage($"玩家[{r.Sender.Name}]的传送请求已超时。");
                continue;
            }
            var format = r.Here
                ? "你被请求传送到玩家[{0}]的当前位置。({1}接受tp / {1}atp，或 {1}拒绝tp / {1}dtp)"
                : "玩家[{0}]要求传送到你当前位置。({1}接受tp / {1}atp，或 {1}拒绝tp / {1}dtp)";
            r.Target.SendInfoMessage(string.Format(format, r.Sender.Name, Commands.Specifier));
        }
    }

    private void RemoveSender(int slot)
    {
        foreach (var entry in _incoming)
            if (entry.Value.Sender.Index == slot) _incoming.Remove(entry.Key);
    }

    private void OnTransfer(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> args)
    {
        int index = args.Content.Who;
        lock (_gate) { _incoming.Remove(index); RemoveSender(index); }
    }

    private void OnPlayerLogout(PlayerLogoutEventArgs e)
    {
        if (e.Player != null && ReferenceEquals(GetPlayer(e.Player.Index), e.Player)) ClearPlayer(e.Player.Index);
    }

    private void OnReset(ref ReadonlyNoCancelEventArgs<SocketResetEvent> args) => ClearPlayer(args.Content.Who);

    private void ClearPlayer(int index)
    {
        if ((uint)index >= 256) return;
        GetPlayer(index)?.RemoveData(PreferenceKey);
        lock (_gate) { _incoming.Remove(index); RemoveSender(index); }
    }

    private void Execute(CommandArgs args, Action<CommandArgs> run)
    {
        lock (_gate)
        {
            if (!_running || !ReferenceEquals(GetPlayer(args.Player.Index), args.Player)) return;
            Interlocked.Increment(ref _inFlight);
        }
        try { run(args); }
        finally { Interlocked.Decrement(ref _inFlight); }
    }

    private void TPA(CommandArgs e) => Execute(e, a => RequestTransfer(a, false));
    private void TPAHere(CommandArgs e) => Execute(e, a => RequestTransfer(a, true));
    private void TPAccept(CommandArgs e) => Execute(e, Accept);
    private void TPDeny(CommandArgs e) => Execute(e, Deny);
    private void TPAutoAccept(CommandArgs e) => Execute(e, a => Toggle(a.Player, 1));
    private void TPAutoDeny(CommandArgs e) => Execute(e, a => Toggle(a.Player, -1));

    private void RequestTransfer(CommandArgs e, bool here)
    {
        if (!_running || !TryFindTarget(e, here, out var target)) return;
        var sender = e.Player;
        if (ReferenceEquals(target, sender))
        {
            sender.SendErrorMessage("禁止向自己发送传送请求！");
            return;
        }
        var world = sender.GetCurrentServer();
        if (!Linked(world, target.GetCurrentServer()))
        {
            sender.SendErrorMessage("当前地图与目标地图不能互传。");
            return;
        }
        if (!CanTeleportTo(sender, target))
        {
            sender.SendErrorMessage($"你无法传送到玩家[{target.Name}]。");
            return;
        }
        var config = _config;
        long interval = config.IntervalInSeconds * 1000L;
        long now = Environment.TickCount64;
        var request = new Request(sender, target, here, interval,
            now + (config.TimeoutCount + 1L) * interval) { Next = now + interval };
        if ((target.TPAllow && Preference(target) == 1) || HasOverride(sender))
        {
            TeleportAndNotify(request, automatic: true);
            return;
        }
        lock (_gate)
        {
            if (!_running || !request.Current) return;
            if (_incoming.TryGetValue(target.Index, out var old) && old.Current && old.Expires > now)
            {
                sender.SendErrorMessage($"玩家[{target.Name}]已被其他玩家发出传送请求。");
                return;
            }
            RemoveSender(sender.Index);
            _incoming[target.Index] = request;
        }
        sender.SendSuccessMessage($"已成功向玩家[{target.Name}]发出传送请求。");
    }

    private Request? Take(TSPlayer target)
    {
        lock (_gate)
        {
            if (_incoming.Remove(target.Index, out var r) && ReferenceEquals(r.Target, target)
                && r.Current && r.Expires > Environment.TickCount64) return r;
        }
        target.SendErrorMessage("你暂时没有收到其他玩家的传送请求。");
        return null;
    }

    private void Accept(CommandArgs e)
    {
        if (!_running) return;
        var r = Take(e.Player);
        if (!_running || r == null || !r.Current) return;
        TeleportAndNotify(r, automatic: false);
    }

    private void Deny(CommandArgs e)
    {
        if (!_running) return;
        var r = Take(e.Player);
        if (r == null) return;
        e.Player.SendSuccessMessage($"已拒绝玩家[{r.Sender.Name}]的传送请求。");
        r.Sender.SendErrorMessage($"玩家[{e.Player.Name}]拒绝你的传送请求。");
    }

    private void Toggle(TSPlayer player, int mode)
    {
        lock (_gate)
        {
            if (!player.IsLoggedIn || player.Account == null)
            {
                player.SendErrorMessage("请先登录再设置自动传送。");
                return;
            }
            int current = Preference(player);
            if (current == -mode)
            {
                player.SendErrorMessage(mode == 1 ? "请先解除自动拒绝传送。" : "请先解除自动接受传送。");
                return;
            }
            if (current == mode) player.RemoveData(PreferenceKey);
            else player.SetData(PreferenceKey, Tuple.Create((object)player.Account, mode));
            player.SendInfoMessage($"{(current == mode ? "解除" : "启用")}自动{(mode == 1 ? "接受" : "拒绝")}传送请求。");
        }
    }

    private bool TryFindTarget(CommandArgs e, bool here, out TSPlayer target)
    {
        target = null!;
        if (e.Parameters.Count == 0)
        {
            e.Player.SendErrorMessage($"格式错误，正确格式为：{Commands.Specifier}{(here ? "tpahere" : "tpa")} <玩家>");
            return false;
        }

        var matches = TSPlayer.FindByNameOrID(string.Join(" ", e.Parameters));
        if (matches.Count == 0)
        {
            e.Player.SendErrorMessage("找不到这位玩家。");
            return false;
        }
        if (matches.Count > 1)
        {
            e.Player.SendErrorMessage("匹配到多于一位玩家。");
            return false;
        }

        target = matches[0];
        return true;
    }

    private bool CanTeleportTo(TSPlayer source, TSPlayer target)
    {
        return (target.TPAllow && Preference(target) != -1) || HasOverride(source);
    }

    private static bool HasOverride(TSPlayer player)
    {
        return player.Group?.HasPermission(Permissions.tpoverride) == true;
    }

    private static TSPlayer? GetPlayer(int index)
    {
        if (index < 0 || index >= TShock.Players.Length) return null;
        return TShock.Players[index];
    }

    private void TeleportAndNotify(Request request, bool automatic)
    {
        var (sender, target) = (request.Sender, request.Target);
        var mover = request.Here ? target : sender;
        var destination = request.Here ? sender : target;
        var anchor = request.Here ? request.From : request.To;
        // Capture the accepted position, never the original request position.
        var position = destination.TPlayer.position;
        bool Valid() => _running && request.Current && Linked(request.From.World, request.To.World) && CanTeleportTo(sender, target)
            && sender.HasPermission("tprequest.tpat")
            && (automatic ? Preference(target) == 1 || HasOverride(sender) : target.HasPermission("tprequest.gettpr"));
        bool Live() => _running && request.From.Connected && request.To.Connected;
        Interlocked.Increment(ref _inFlight);
        int finished = 0;
        bool Finish()
        {
            if (Interlocked.Exchange(ref finished, 1) != 0) return false;
            Interlocked.Decrement(ref _inFlight);
            return true;
        }
        try
        {
            WorldTeleport.Move(mover, anchor.World, Valid,
                () => Live() && anchor.Current && destination.Active && !destination.TPlayer.dead ? position : null,
                () =>
                {
                    if (!Finish() || !Live()) return;
                    mover.SendSuccessMessage($"已传送到玩家[{destination.Name}]的位置。");
                    destination.SendSuccessMessage($"玩家[{mover.Name}]已传送到你的位置。");
                },
                () =>
                {
                    if (!Finish() || !_running) return;
                    if (request.From.Connected && (sender != mover || request.From.Current)) sender.SendInfoMessage("传送未完成，请确认双方所在地图后重试。");
                    if (request.To.Connected && (target != mover || request.To.Current)) target.SendInfoMessage("传送请求已结束。");
                });
        }
        catch
        {
            Finish();
            throw;
        }
    }

    private void LoadConfig(bool create)
    {
        var exists = File.Exists(ConfigPath);
        if (!exists && !create) throw new FileNotFoundException("缺少 tpconfig.json");
        var next = exists
            ? Newtonsoft.Json.JsonConvert.DeserializeObject<RequestConfig>(File.ReadAllText(ConfigPath))
            : new RequestConfig();
        if (next == null || next.IntervalInSeconds is < 1 or > 86400 || next.TimeoutCount is < 0 or > 86400)
            throw new InvalidDataException("传送间隔应为 1 到 86400 秒，超时次数应为 0 到 86400。");
        if (!exists)
        {
            using var file = new FileStream(ConfigPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            next.Write(file);
        }
        _config = next;
    }

    private void OnReload(ReloadEventArgs args)
    {
        if (!_running) return;
        try { LoadConfig(create: false); }
        catch (Exception ex)
        {
            TShock.Log.Error("[TeleportRequest] 配置未重读 " + ex.GetType().Name);
            args.Player?.SendErrorMessage("[TeleportRequest] 请检查 tpconfig.json，已保留上次配置。");
            return;
        }
        args.Player?.SendSuccessMessage("[TeleportRequest] 配置已重新加载。");
    }
}
