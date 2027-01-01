using System.Collections.Concurrent;
using EdgeStitch.Config;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Localization;
using Terraria.Net.Sockets;
using TrProtocol.NetPackets;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

namespace EdgeStitch.Core;

/// <summary>One pending landing per connection for edges, items and command travel.</summary>
public sealed partial class EdgeTransferManager : IWorldTeleport
{
    const float TilePx = 16;
    sealed class SpawnObservation { public volatile bool Completed; }
    sealed class PendingTransfer
    {
        public ServerContext Source = null!, Target = null!;
        public Player Owner = null!;
        public TSPlayer OwnerTS = null!;
        public ISocket Socket = null!;
        public Vector2 Position, Velocity;
        public long IssuedAt, LastLandingAt;
        public volatile bool NativeComplete, SpawnProcessed, Landed, ClientArrived;
        public int LandingAttempts;
        public volatile SpawnObservation? Spawn;
        public bool? ArrivalEdgeEast, SourceEdgeEast;
        public string? EdgeDenial;
        public Func<ServerContext, TSPlayer, Vector2?>? Resolve;
        public Action<TSPlayer>? Arrived;
        public Action? Failed;
        public bool Returning;
        public Vector2 Origin;
        public object? Account;
        public volatile bool SpawnRejected;
        public int Style = 6;
    }
    sealed record MotionSample(Player Owner, ISocket Socket, Vector2 Velocity, long At);
    readonly ConcurrentDictionary<int, PendingTransfer> _pending = new();
    readonly ConcurrentDictionary<int, long> _cooldown = new();
    sealed record ArrivalEdge(ServerContext World, ISocket Socket, bool East, bool Denied = false);
    readonly ConcurrentDictionary<int, ArrivalEdge> _arrivalEdges = new();
    readonly ConcurrentDictionary<int, MotionSample> _motion = new();
    readonly ConcurrentDictionary<string, long> _lastWarn = new();
    public EdgeStitchConfig Config { get; set; } = new();
    private volatile bool _stopped;

    internal void Stop()
    {
        _stopped = true;
        _pending.Clear();
        _residents.Clear();
    }

    internal bool HasManagedPassage(int who, ServerContext source, ServerContext target) =>
        _pending.TryGetValue(who, out var op) && !op.NativeComplete && op.Resolve != null &&
        ReferenceEquals(op.Source, source) && ReferenceEquals(op.Target, target) && Owns(who, op, source);

    internal bool Travel(TSPlayer ts, ServerContext target, Func<ServerContext, TSPlayer, Vector2?> resolve,
        Action<TSPlayer>? arrived, int style, Action? failed = null, bool returning = false)
    {
        int who = ts.Index;
        var source = ts.GetCurrentServer();
        if (_stopped || !Config.Enabled || source == null || !target.IsRunning || !ts.IsLoggedIn ||
            !source.Dispatcher.CheckAccess() || (uint)who >= Main.maxPlayers ||
            source.Main.maxTilesX != target.Main.maxTilesX || source.Main.maxTilesY != target.Main.maxTilesY)
            return false;
        if (Config.RequireRpgAdmission && source != target && Denial(ts, target) is string reason)
        {
            ts.SendInfoMessage(reason);
            return false;
        }
        var op = new PendingTransfer {
            Source = source, Target = target, Owner = ts.TPlayer, OwnerTS = ts,
            Socket = UnifiedServerCoordinator.globalClients[who].Socket,
            Resolve = resolve, Arrived = arrived, Style = style, IssuedAt = Environment.TickCount64,
            Failed = failed, Returning = returning, Origin = ts.TPlayer.position, Account = ts.Account
        };
        if (!Owns(who, op, source) || !_pending.TryAdd(who, op)) return false;
        try
        {
            if (source == target)
            {
                op.NativeComplete = op.SpawnProcessed = true;
                return true;
            }
            UnifiedServerCoordinator.TransferPlayerToServer((byte)who, target, ignoreChecks: false);
            if (!Owns(who, op, target) || !op.NativeComplete)
            {
                if (RecoverPublished(who, op)) return true;
                Remove(who, op);
                return false;
            }
            _cooldown[who] = op.IssuedAt + 500;
            return true;
        }
        catch (Exception ex)
        {
            Warn("travel", $"跨图请求失败：{ex.Message}");
            if (RecoverPublished(who, op)) return true;
            Remove(who, op);
            return false;
        }
    }

    public void OnPostUpdate(ServerContext server)
    {
        if (_stopped) return;
        ProcessPending(server);
        if (!Config.Enabled || Config.WorldChain.Count < 2) return;
        int index = Config.WorldChain.FindIndex(n => string.Equals(n, server.Name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return;
        long now = Environment.TickCount64;
        var edges = Config.Resolve(server.Name);
        int left = Math.Max(40, edges?.West ?? Config.EdgeBandTiles);
        int right = Math.Min(server.Main.maxTilesX - 40, edges?.East ?? server.Main.maxTilesX - Config.EdgeBandTiles);
        for (int who = 0; who < server.Main.player.Length && who < UnifiedServerCoordinator.globalClients.Length; who++)
        {
            Player? player = server.Main.player[who];
            if (player is null || !player.active || player.dead || player.ghost ||
                UnifiedServerCoordinator.GetClientCurrentlyServer((byte)who) != server) continue;
            var socket = UnifiedServerCoordinator.globalClients[who].Socket;
            var ts = who < TShock.Players.Length ? TShock.Players[who] : null;
            if (socket == null || ts == null) continue;
            _motion.TryGetValue(who, out var previous);
            if (previous != null && (!ReferenceEquals(previous.Owner, player) || !ReferenceEquals(previous.Socket, socket))) previous = null;
            if (Math.Abs(player.velocity.X) > .01f) _motion[who] = new(player, socket, player.velocity, now);
            if (_pending.ContainsKey(who)) continue;
            if (Config.RequireRpgAdmission && index is 0 or 2 && !CheckResidence(server, ts, socket, now)) continue;
            // At zero inset, a stationary player still touches the arrival edge after cooldown.
            // Re-arm only once the body has moved back inside the world.
            if (_arrivalEdges.TryGetValue(who, out var edge))
            {
                int line = edge.East ? right : left;
                if (ReferenceEquals(edge.World, server) && ReferenceEquals(edge.Socket, socket) &&
                    (edge.Denied ? AdmissionPolicy.HoldEdge(edge.East, line, player.position.X, player.width,
                        edge.East ? player.controlRight : player.controlLeft) :
                    SeamMotion.Touches(player.position.X, player.width, line, edge.East))) continue;
                _arrivalEdges.TryRemove(who, out _);
            }
            if (_cooldown.TryGetValue(who, out long until) && now < until) continue;
            bool pushingEast = !Config.RequireOutwardVelocity || player.velocity.X > .01f || player.controlRight;
            bool pushingWest = !Config.RequireOutwardVelocity || player.velocity.X < -.01f || player.controlLeft;
            bool east;
            if (pushingEast && SeamMotion.Touches(player.position.X, player.width, right, true)) east = true;
            else if (pushingWest && SeamMotion.Touches(player.position.X, player.width, left, false)) east = false;
            else continue;
            int neighbor = index + (east ? 1 : -1);
            ServerContext? target = ResolveNeighbor(neighbor);
            if (Config.RequireRpgAdmission && (Config.Loop || neighbor is >= 0 and <= 2))
            {
                string? refusal = target == null || target.Main.maxTilesX != server.Main.maxTilesX ||
                    target.Main.maxTilesY != server.Main.maxTilesY ? "目标地图尚未就绪。" : Denial(ts, target);
                if (refusal != null)
                {
                    RejectEdge(server, ts, socket, east, left, right, refusal);
                    continue;
                }
            }
            if (target == null || ReferenceEquals(target, server)) continue;
            if (target.Main.maxTilesX != server.Main.maxTilesX || target.Main.maxTilesY != server.Main.maxTilesY)
            { Warn(server.Name + "->" + target.Name, "世界尺寸不同，已拒绝接缝换乘。"); continue; }
            var targetEdges = Config.Resolve(target.Name);
            int targetEdge = east ? Math.Max(40, targetEdges?.West ?? Config.EdgeBandTiles) :
                Math.Min(target.Main.maxTilesX - 40, targetEdges?.East ?? target.Main.maxTilesX - Config.EdgeBandTiles);
            Vector2 At(int inset, float y) => SeamMotion.Position(east, targetEdge, player.width, y, inset);
            bool grounded = Math.Abs(player.velocity.Y) < .01f &&
                HasFloor(server, player.position, player.width, player.height);
            var spot = LandingSearch.Choose(player.position.Y, player.height, Config.LandingInsetTiles,
                grounded, Config.GroundSearchTiles,
                (inset, y) => IsPositionClear(target, At(inset, y), player.width, player.height),
                (inset, y) => HasFloor(target, At(inset, y), player.width, player.height));
            var destination = At(spot.Inset, spot.Y);
            if (!IsPositionInBounds(target, destination, player.width, player.height)) continue;
            var velocity = SeamMotion.Velocity(player.velocity, previous?.Velocity ?? player.velocity, east,
                previous == null ? long.MaxValue : now - previous.At, east ? player.controlRight : player.controlLeft);
            var operation = new PendingTransfer { Source = server, Target = target, Owner = player, OwnerTS = ts, Socket = socket,
                Position = destination, Velocity = velocity, IssuedAt = now, Origin = player.position, Account = ts.Account,
                SourceEdgeEast = east, ArrivalEdgeEast = spot.Inset == 0 ? !east : null };
            if (!_pending.TryAdd(who, operation)) continue;
            try
            {
                // Retain native PreServerTransfer and target admission checks. Never bypass.
                UnifiedServerCoordinator.TransferPlayerToServer((byte)who, target, ignoreChecks: false);
                if (UnifiedServerCoordinator.GetClientCurrentlyServer((byte)who) != target)
                {
                    if (Remove(who, operation) && Config.RequireRpgAdmission && Owns(who, operation, server))
                        RejectEdge(server, ts, socket, east, left, right, operation.EdgeDenial ?? "暂时无法进入目标地图。");
                    continue;
                }
                _cooldown[who] = now + Math.Clamp(Config.CooldownMs, 0, 500);
                if (Config.TransferLog) TShock.Log.Info($"[EdgeStitch][ISSUE] {player.name} {server.Name}→{target.Name} " +
                    $"xy={destination.X / 16:F2},{destination.Y / 16:F2} velocity={velocity.X:F2},{velocity.Y:F2}; wait=spawn-processed");
            }
            catch (Exception ex)
            {
                if (!Config.RequireRpgAdmission) { Remove(who, operation); throw; }
                Warn("edge", $"边界换乘失败：{ex.Message}");
                if (!RecoverPublished(who, operation) && Remove(who, operation) && Owns(who, operation, server))
                    RejectEdge(server, ts, socket, east, left, right, "边界换乘失败，已取消本次换图。");
            }
        }
    }
    static bool Owns(int who, PendingTransfer p, ServerContext server) =>
        who >= 0 && who < UnifiedServerCoordinator.globalClients.Length && who < TShock.Players.Length &&
        ReferenceEquals(UnifiedServerCoordinator.globalClients[who].Socket, p.Socket) &&
        ReferenceEquals(TShock.Players[who], p.OwnerTS) && ReferenceEquals(UnifiedServerCoordinator.players[who], p.Owner) &&
        ReferenceEquals(server.Main.player[who], p.Owner) && p.Owner.active && !p.Owner.dead && !p.Owner.ghost &&
        UnifiedServerCoordinator.globalClients[who].IsActive &&
        UnifiedServerCoordinator.globalClients[who].Status == RemoteClient.ConnStatus.Active &&
        ReferenceEquals(UnifiedServerCoordinator.GetClientCurrentlyServer((byte)who), server);
    bool IsCurrent(int who, PendingTransfer p) => _pending.TryGetValue(who, out var current) && ReferenceEquals(p, current);
    bool Remove(int who, PendingTransfer p) => ((ICollection<KeyValuePair<int, PendingTransfer>>)_pending).Remove(new(who, p));
    public void OnPostServerTransfer(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> args)
    {
        var e = args.Content;
        if (Config.RequireRpgAdmission) _residents.TryRemove(e.Who, out _);
        if (!_pending.TryGetValue(e.Who, out var p)) return;
        if (p.NativeComplete || p.Source != e.From || p.Target != e.Server || !Owns(e.Who, p, e.Server))
        { Remove(e.Who, p); return; } // any subsequent route change invalidates the prior operation, including ABA
        p.NativeComplete = true;
    }
    public void OnSpawnPacket(ref ReceivePacketEvent<SpawnPlayer> args)
    {
        if (!_pending.TryGetValue(args.Who, out var p) || p.Target != args.Server) return;
        if (args.Packet.Context != PlayerSpawnContext.SpawningIntoWorld || !Owns(args.Who, p, args.Server))
        { Remove(args.Who, p); return; }
        p.Spawn = new SpawnObservation();
        args.PacketProcessed += (in ReceivePacketEvent<SpawnPlayer> done, PacketHandleMode mode) => OnSpawnProcessed(p, in done, mode);
    }
    // TShock can consume the spawn packet after performing an SSC spawn itself.
    // Observe only the matching packet, never the earlier native transfer or a respawn.
    internal void ObserveSpawn(On.Terraria.Player.orig_Spawn orig, Player player, UnifiedServerProcess.RootContext root, PlayerSpawnContext context)
    {
        int who = player.whoAmI;
        SpawnObservation? observation = null;
        if (context == PlayerSpawnContext.SpawningIntoWorld && root is ServerContext server &&
            _pending.TryGetValue(who, out var p) && ReferenceEquals(p.Owner, player) &&
            ReferenceEquals(p.Target, server) && server.Main.ServerSideCharacter)
            observation = p.Spawn;
        orig(player, root, context);
        if (Config.RequireRpgAdmission && root is ServerContext world && Config.Index(world.Name) is 0 or 2)
            _residents.TryRemove(who, out _);
        if (observation != null) observation.Completed = true;
    }

    void OnSpawnProcessed(PendingTransfer p, in ReceivePacketEvent<SpawnPlayer> args, PacketHandleMode mode)
    {
        if (!IsCurrent(args.Who, p)) return;
        var observation = p.Spawn;
        p.Spawn = null;
        if (!LandingSearch.SpawnAccepted(mode == PacketHandleMode.Cancel, args.Server.Main.ServerSideCharacter,
            observation?.Completed == true) || !Owns(args.Who, p, args.Server)) { p.SpawnRejected = true; return; }
        // Duplicate spawn acknowledgements must not rewind a player who is already moving.
        p.SpawnProcessed = true;
    }
    public void OnPlayerControls(ref ReceivePacketEvent<PlayerControls> args)
    {
        if (!_pending.TryGetValue(args.Who, out var p) || p.Target != args.Server) return;
        if (!Owns(args.Who, p, args.Server)) { Remove(args.Who, p); return; }
        if (p.ClientArrived) return;
        if (p.Landed && LandingSearch.ArrivalMatches(args.Packet.Position.X - p.Position.X,
            args.Packet.Position.Y - p.Position.Y, p.Velocity.Length(), Environment.TickCount64 - p.LastLandingAt))
        { p.ClientArrived = true; return; }
        args.HandleMode = PacketHandleMode.Cancel; args.StopPropagation = true;
    }
    void ProcessPending(ServerContext server)
    {
        long now = Environment.TickCount64;
        foreach (var row in _pending)
        {
            int who = row.Key; var p = row.Value;
            // The target may tick while the source is still publishing the route.
            if (p.Target != server || !p.NativeComplete) continue;
            if (!Owns(who, p, server) || ((p.Resolve != null || Config.RequireRpgAdmission) &&
                !ReferenceEquals(p.OwnerTS.Account, p.Account))) { Remove(who, p); continue; }
            if (p.SpawnRejected || now - p.IssuedAt > 8000) { FailLanding(server, who, p); continue; }
            if (!p.SpawnProcessed) continue;
            if (Config.RequireRpgAdmission && (!p.Landed || p.ClientArrived) &&
                Config.Index(server.Name) is 0 or 2 && Denial(p.OwnerTS, server) is string denial)
            {
                p.OwnerTS.SendInfoMessage(denial);
                FailLanding(server, who, p);
                continue;
            }
            if (!p.Landed)
            {
                try { TryLand(server, who, p, now); }
                catch (Exception ex) { FailLanding(server, who, p); Warn("land", $"落点处理失败：{ex.Message}"); }
            }
            else if (p.ClientArrived)
            {
                if (!Remove(who, p)) continue;
                try { p.Arrived?.Invoke(p.OwnerTS); }
                catch (Exception ex) { Warn("ack", $"到达确认失败：{ex.Message}"); }
            }
            else if (now - p.LastLandingAt > 2000)
            { FailLanding(server, who, p); }
        }
    }
    void TryLand(ServerContext server, int who, PendingTransfer p, long now)
    {
        if (!IsCurrent(who, p) || !Owns(who, p, server) || p.LandingAttempts != 0) return;
        var player = p.Owner;
        if (p.Resolve != null)
        {
            if (!p.OwnerTS.IsLoggedIn || p.Resolve(server, p.OwnerTS) is not Vector2 pos ||
                !WorldTravel.Safe(server, player, pos))
            {
                FailLanding(server, who, p);
                return;
            }
            p.Position = pos;
        }
        if (!IsPositionInBounds(server, p.Position, player.width, player.height)) { FailLanding(server, who, p); return; }
        // One target-tick landing after the actual native spawn completion. No added 25/50ms delay.
        p.LandingAttempts++; p.LastLandingAt = now;
        server.RemoteClient.CheckSection(who, p.Position, 1);
        if (!IsCurrent(who, p) || !Owns(who, p, server)) return;
        p.OwnerTS.SendTileSquareCentered((int)(p.Position.X / 16), (int)(p.Position.Y / 16), 15);
        if (!IsCurrent(who, p) || !Owns(who, p, server)) return;
        player.Teleport(server, p.Position, p.Style, 0);
        if (!IsCurrent(who, p) || !Owns(who, p, server)) return;
        // Native Teleport catches its own effect errors. Honor the chosen landing
        // even if an optional native teleport effect returned early.
        player.position = p.Position;
        player.velocity = p.Velocity; // restore AFTER native Teleport zeroes velocity
        player.fallStart = player.fallStart2 = (int)(p.Position.Y / 16);
        player.grappling[0] = -1; player.grapCount = 0; player.pulley = false;
        server.NetMessage.SendData(65, -1, -1, NetworkText.Empty, 0, player.whoAmI, p.Position.X, p.Position.Y, p.Style, 0, 0);
        if (!IsCurrent(who, p) || !Owns(who, p, server)) return;
        server.NetMessage.SendData(13, -1, -1, NetworkText.Empty, who);
        p.OwnerTS.LastNetPosition = player.position;
        if (p.ArrivalEdgeEast is bool side) _arrivalEdges[who] = new(server, p.Socket, side);
        p.Landed = true;
        if (Config.TransferLog) TShock.Log.Info($"[EdgeStitch][LAND] {player.name} {server.Name} " +
            $"xy={p.Position.X / 16:F2},{p.Position.Y / 16:F2} velocity={player.velocity.X:F2},{player.velocity.Y:F2} " +
            $"elapsed={now - p.IssuedAt}ms; client-confirmation=pending");
    }
    internal static bool HasFloor(ServerContext server, Vector2 position, int width, int height)
    {
        if (!IsPositionInBounds(server, position, width, height)) return false;
        float feet = position.Y + height;
        int row = (int)MathF.Round(feet / 16f);
        if (MathF.Abs(feet - row * 16f) > 1f) return false;
        int left = (int)(position.X / 16), right = (int)((position.X + width - .01f) / 16);
        for (int x = left; x <= right; x++)
        {
            var tile = server.Main.tile[x, row];
            if (!tile.active() || tile.inActive() || tile.halfBrick() || tile.slope() != 0) continue;
            bool platform = tile.type < Main.tileSolidTop.Length && Main.tileSolidTop[tile.type];
            if (platform ? tile.frameY == 0 : tile.type < server.Main.tileSolid.Length && server.Main.tileSolid[tile.type])
                return true;
        }
        return false;
    }

    public static bool IsPositionInBounds(ServerContext server, Vector2 position, int width, int height) =>
        float.IsFinite(position.X) && float.IsFinite(position.Y) && width > 0 && height > 0 && server.Main.tile != null &&
        position.X >= 40 * 16 && position.X + width <= (server.Main.maxTilesX - 40) * 16 &&
        position.Y >= 32 && position.Y + height < (server.Main.maxTilesY - 2) * 16;
    public static bool IsPositionClear(ServerContext server, Vector2 position, int width, int height)
    {
        if (!IsPositionInBounds(server, position, width, height)) return false;
        int left = (int)Math.Floor(position.X / 16), right = (int)Math.Floor((position.X + width - .01f) / 16);
        int top = (int)Math.Floor(position.Y / 16), bottom = (int)Math.Floor((position.Y + height - .01f) / 16);
        for (int x = left; x <= right; x++) for (int y = top; y <= bottom; y++)
        {
            var t = server.Main.tile[x, y];
            if (t.active() && !t.inActive() && t.type < server.Main.tileSolid.Length && server.Main.tileSolid[t.type] && !Main.tileSolidTop[t.type]) return false;
        }
        return true; // flight and swimming are valid; never force a floor or a different Y
    }
    public void ClearPlayer(int who)
    {
        _residents.TryRemove(who, out _);
        _arrivalEdges.TryRemove(who, out _);
        if (_pending.TryGetValue(who, out var p) && Owns(who, p, p.Target)) return;
        _pending.TryRemove(who, out _); _cooldown.TryRemove(who, out _); _motion.TryRemove(who, out _);
    }
    ServerContext? ResolveNeighbor(int index)
    {
        var chain = Config.WorldChain;
        if (Config.Loop) index = (index % chain.Count + chain.Count) % chain.Count;
        if (index < 0 || index >= chain.Count) return null;
        return UnifiedServerCoordinator.Servers.FirstOrDefault(s => s.IsRunning && string.Equals(s.Name, chain[index], StringComparison.OrdinalIgnoreCase));
    }
    void Warn(string key, string message)
    {
        long now = Environment.TickCount64;
        if (_lastWarn.TryGetValue(key, out long last) && now - last < 10000) return;
        _lastWarn[key] = now; TShock.Log.Warning("[EdgeStitch] " + message);
    }
    public List<string> Describe() => [
        "世界链: " + string.Join(" — ", Config.WorldChain),
        .. Config.RequireRpgAdmission
            ? new[] { $"RPG准入必需=True · 已注册={AppDomain.CurrentDomain.GetData(AdmissionPolicy.Key) is Func<TSPlayer, ServerContext, string?>}" }
            : Array.Empty<string>(),
        $"启用={Config.Enabled} · 活动边界接触触发 · 对侧内缩{Math.Clamp(Config.LandingInsetTiles, 0, 1)}格 · 同Y/惯性保留",
        $"地面优先，上下各查 {Math.Clamp(Config.GroundSearchTiles, 10, 20)} 格，空中同高优先，全堵仍同高换乘",
        $"环形={Config.Loop} · 昼夜={Config.SyncClock} · 天气={Config.SyncWeather} · BOSS={Config.SyncProgress} · 困难转化={Config.SyncHardmode}",
        .. Config.WorldChain.Select(n => { var s = UnifiedServerCoordinator.Servers.FirstOrDefault(w => w.Name == n && w.IsRunning); return n + (s == null ? "：未运行" : $"：{s.Main.maxTilesX}×{s.Main.maxTilesY}"); })
    ];
    public List<string> Validate(bool includeRuntime = true)
    {
        var warnings = UtslFeatures.Feature.Slot.Current(Config.WorldChain.ToArray(),
            Config.SyncEnabled, Config.ReferenceWorld, Config.TriggerMarginTiles, Config.LandingInsetTiles);
        if (includeRuntime) foreach (var n in Config.WorldChain)
            if (!UnifiedServerCoordinator.Servers.Any(w => w.IsRunning && string.Equals(w.Name, n, StringComparison.OrdinalIgnoreCase))) warnings.Add(n + " 未运行。");
        return warnings;
    }
}
