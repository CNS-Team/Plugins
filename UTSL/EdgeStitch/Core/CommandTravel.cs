using Microsoft.Xna.Framework;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Servers;

namespace EdgeStitch.Core;

public sealed partial class EdgeTransferManager
{
    public string? Label(ServerContext world) => !_stopped && Config.Survival && Config.Enabled
        ? Config.Index(world.Name) switch { 0 => "西", 1 => "中", 2 => "东", _ => null }
        : null;

    public bool Start(TSPlayer mover, ServerContext target, Func<Vector2?> resolve, Action arrived, Action failed)
    {
        if (Label(mover.GetCurrentServer()) == null || Label(target) == null) return false;
        return Travel(mover, target, (world, actor) =>
            resolve() is Vector2 point ? SafePoint(world, actor, point) : null, _ => arrived(), 1, failed);
    }

    private static Vector2? SafePoint(ServerContext world, TSPlayer actor, Vector2 point) =>
        WorldTravel.Safe(world, actor.TPlayer, point) ? point : WorldTravel.Nearby(world, actor.TPlayer, point, 16);

    // 普通服沿用命令返程。必需模式下三图内的接缝、道具和 Go 也只返程一次。
    // 附加图保留专用的持久返程记录。
    private void FailLanding(ServerContext current, int who, PendingTransfer p)
    {
        if (!Remove(who, p) || !Owns(who, p, current)) return;
        bool protectedTrip = Config.RequireRpgAdmission && Label(current) != null && Label(p.Source) != null;
        if (p.Failed == null && !protectedTrip)
        {
            if (p.Resolve != null) p.OwnerTS.SendInfoMessage("目标位置暂时不可用，已保留当前落点。");
            else Warn(current.Name + who + ":arrival", "接缝握手未确认，已结束本次换乘保护。");
            return;
        }
        var actor = p.OwnerTS;
        if (_stopped || !actor.IsLoggedIn || !ReferenceEquals(actor.Account, p.Account)) return;
        if (!p.Returning && p.Source != current)
        {
            bool CanReturn(ServerContext world) => world.IsRunning && Label(world) != null &&
                world.CheckPlayerCanJoinIn(p.Owner, UnifiedServerCoordinator.globalClients[who], out _);
            Vector2? Origin(ServerContext world, TSPlayer ts)
            {
                if (p.SourceEdgeEast is not bool east) return SafePoint(world, ts, p.Origin);
                var edges = Config.Resolve(world.Name);
                int left = Math.Max(40, edges?.West ?? Config.EdgeBandTiles);
                int right = Math.Min(world.Main.maxTilesX - 40, edges?.East ?? world.Main.maxTilesX - Config.EdgeBandTiles);
                _arrivalEdges[who] = new(world, p.Socket, east, Denied: true);
                return RetreatPoint(world, ts, east, left, right, p.Origin.Y);
            }
            if (CanReturn(p.Source) && Travel(actor, p.Source, Origin,
                ts => { ts.SendInfoMessage("未能到达目标，已返回原图。"); p.Failed?.Invoke(); }, 1, p.Failed, returning: true))
                return;
            // 原图已关闭或资格失效时，只有仍在目标图才能改走中图。
            if (protectedTrip && Owns(who, p, current) && ResolveNeighbor(1) is { } middle &&
                middle != current && middle != p.Source && CanReturn(middle) &&
                Travel(actor, middle, SafeSpawn,
                    ts => { ts.SendInfoMessage("原图不可用，已返回中图。"); p.Failed?.Invoke(); }, 1, p.Failed, returning: true))
                return;
        }

        if (!Owns(who, p, current)) return;
        if (SafeSpawn(current, actor) is Vector2 safe)
        {
            actor.Teleport(safe.X, safe.Y);
            actor.SendInfoMessage("原位置不可用，已安置在本图出生点附近。");
        }
        else
        {
            actor.TeleportToWorldSpawn();
            actor.SendInfoMessage("未能完成传送，已使用本图出生点。");
            Warn(current.Name + ":spawn", "出生点附近未找到可站立位置，已使用原版出生点。");
        }
        p.Failed?.Invoke();
    }
}
