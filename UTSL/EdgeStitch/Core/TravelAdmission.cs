using System.Collections.Concurrent;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Net.Sockets;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Servers;

namespace EdgeStitch.Core;

public sealed partial class EdgeTransferManager
{
    internal WorldSync? Sync { get; set; }

    // 宿主已切换归属后才抛错时，只标记失败，返程交由目标图下一次更新。
    private bool RecoverPublished(int who, PendingTransfer op)
    {
        if (!Config.RequireRpgAdmission || op.Source == op.Target || !IsCurrent(who, op) ||
            !Owns(who, op, op.Target)) return false;
        op.SpawnRejected = true;
        op.NativeComplete = true;
        return true;
    }

    internal string? Denial(TSPlayer? actor, ServerContext target)
    {
        var cfg = Config;
        int index = cfg.Index(target.Name);
        if (index < 0) return null; // 附加图仍由专用通道和原有钩子检查
        if (cfg.RequireRpgAdmission)
        {
            if (index == 1)
                return target.IsRunning && !target.Main.hardMode ? null : "中图尚未就绪。";
            if (Sync is not { } sync) return "三图同步尚未就绪。";
            if (sync.SideDenial(target, index) is string reason) return reason;
            if (actor is not { Active: true, IsLoggedIn: true }) return "请先在中图登录角色。";
        }
        else
        {
            if (Sync?.Ready(target) != true || (WorldGen.TransformingWorld && target.Main.hardMode))
                return "目标地图尚未就绪，请稍后再试。";
            if (WorldTravel.Admission == null) return null;
            if (actor == null) return "角色未就绪。";
        }
        return AdmissionPolicy.Check(actor, target, cfg.RequireRpgAdmission, WorldTravel.Admission,
            message => Warn("admission", message));
    }

    internal bool RecordEdgeDenial(int who, ServerContext source, ServerContext target, string reason)
    {
        if (!Config.RequireRpgAdmission || !_pending.TryGetValue(who, out var op) ||
            op.Source != source || op.Target != target || op.Resolve != null || !Owns(who, op, source)) return false;
        op.EdgeDenial = reason;
        return true;
    }

    private static Vector2? SafeSpawn(ServerContext world, TSPlayer actor) => SafeSpawn(world, actor, null);

    private static Vector2? SafeSpawn(ServerContext world, TSPlayer actor, Func<Vector2, bool>? inside)
    {
        var p = actor.TPlayer;
        var spawn = new Vector2(world.Main.spawnTileX * 16f - p.width / 2f, world.Main.spawnTileY * 16f - p.height);
        return WorldTravel.Nearby(world, p, spawn, 32, inside);
    }

    private static Vector2? RetreatPoint(ServerContext world, TSPlayer actor, bool east, int left, int right, float y)
    {
        var p = actor.TPlayer;
        var desired = new Vector2(east ? (right - 5) * 16f - p.width : (left + 5) * 16f, y);
        // TSPlayer.Teleport 会按原版 40 格边界夹取坐标，不能把已检查的点夹进方块。
        bool Inside(Vector2 pos) =>
            pos.X >= (left + 2) * 16f && pos.X + p.width <= (right - 2) * 16f &&
            pos.Y >= 640 && pos.Y + p.height <= world.Main.bottomWorld - 640;
        return WorldTravel.Nearby(world, p, desired, 10, Inside) ?? SafeSpawn(world, actor, Inside);
    }

    private void RejectEdge(ServerContext world, TSPlayer actor, ISocket socket, bool east, int left, int right, string reason)
    {
        int who = actor.Index;
        var p = actor.TPlayer;
        if (actor.GetCurrentServer() != world || !ReferenceEquals(world.Main.player[who], p) ||
            !ReferenceEquals(UnifiedServerCoordinator.globalClients[who].Socket, socket)) return;
        _arrivalEdges[who] = new(world, socket, east, Denied: true);
        _cooldown[who] = Environment.TickCount64 + 1000;
        _motion.TryRemove(who, out _);
        var point = RetreatPoint(world, actor, east, left, right, p.position.Y);
        p.velocity = Vector2.Zero;
        p.grappling[0] = -1;
        p.grapCount = 0;
        p.pulley = false;
        if (point is Vector2 safe && actor.Teleport(safe.X, safe.Y))
        {
            p.position = actor.LastNetPosition = safe;
            p.fallStart = p.fallStart2 = (int)(safe.Y / 16);
        }
        else
            Warn(world.Name + ":retreat", "边界与出生点附近没有可用安全落点，已停止换乘。");
        actor.SendInfoMessage(reason);
    }

    // 只在所属世界更新回调复核首次到达、重生、换角及插件卸载。不能每帧调用 RPG。
    private sealed record Residence(ServerContext World, ISocket Socket, TSPlayer Actor, object? Account, long Next, bool Allowed);
    private readonly ConcurrentDictionary<int, Residence> _residents = new();

    private bool CheckResidence(ServerContext world, TSPlayer actor, ISocket socket, long now)
    {
        int who = actor.Index;
        if (_residents.TryGetValue(who, out var old) && old.World == world && old.Socket == socket &&
            old.Actor == actor && ReferenceEquals(old.Account, actor.Account) && now < old.Next) return old.Allowed;
        if (!actor.IsLoggedIn || !actor.Active || UnifiedServerCoordinator.globalClients[who].State != 10) return false;
        string? reason = Denial(actor, world);
        _residents[who] = new(world, socket, actor, actor.Account, now + 5000, reason == null);
        if (reason == null) return true;
        if (ResolveNeighbor(1) is { } middle && Travel(actor, middle, SafeSpawn, null, 1, returning: true))
            actor.SendInfoMessage(reason + " 正在返回中图。");
        else Warn(world.Name + ":residence", "角色不满足两侧准入，暂时无法回中图。");
        return false;
    }
}
