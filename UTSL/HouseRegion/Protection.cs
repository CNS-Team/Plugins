using Terraria;
using TrProtocol.NetPackets;
using TShockAPI;
using TShockAPI.Hooks;
using UnifiedServerProcess;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

namespace HouseRegion;

public sealed partial class HousePlugin
{
    private readonly AsyncLocal<TSPlayer?> editing = new();

    void LazyAPI.IRegionHandlers.Packet(On.Terraria.MessageBuffer.orig_GetData_RootContext_int_int_refInt32 orig,
        MessageBuffer self, RootContext root, int start, int length, out int type)
    {
        var previous = editing.Value;
        editing.Value = (uint)self.whoAmI < TShock.Players.Length ? TShock.Players[self.whoAmI] : null;
        try { orig(self, root, start, length, out type); }
        finally { editing.Value = previous; }
    }

    void LazyAPI.IRegionHandlers.Kill(On.Terraria.WorldGenSystemContext.orig_KillTile orig, WorldGenSystemContext self,
        int x, int y, bool fail, bool effectOnly, bool noItem)
    {
        if (self.root is ServerContext w && w.IsRunning && Blocked(w, editing.Value, x, y)) return;
        orig(self, x, y, fail, effectOnly, noItem);
    }

    void LazyAPI.IRegionHandlers.Wall(On.Terraria.WorldGenSystemContext.orig_KillWall orig, WorldGenSystemContext self,
        int x, int y, bool fail)
    {
        if (self.root is ServerContext w && w.IsRunning && Blocked(w, editing.Value, x, y)) return;
        orig(self, x, y, fail);
    }

    private static bool MayEdit(House h, TSPlayer? actor, ServerContext world) =>
        actor != null && actor.RealPlayer && Ready(actor, world) && (h.Allows(actor.Account.ID) || Admin(actor));

    private bool Blocked(ServerContext world, TSPlayer? actor, int x, int y) =>
        running && world.Main.ActiveWorldFileData != null && book.At(Id(world), x, y) is { } h && !MayEdit(h, actor, world);

    void LazyAPI.IRegionHandlers.OnBuild(PlayerHasBuildPermissionEventArgs e)
    {
        if (e.Player.RealPlayer && e.Player.GetCurrentServer() is { } world && Blocked(world, e.Player, e.X, e.Y))
            e.Result = PermissionHookResult.Denied; // never grant over spawn, TShock regions or other plugins
    }

    void LazyAPI.IRegionHandlers.Tile(ref ReceivePacketEvent<TileChange> e)
    {
        var world = e.Server;
        int index = e.Who, x = e.Packet.Position.X, y = e.Packet.Position.Y;
        var p = TShock.Players[index];
        if (!running || p == null || !world.WorldGen.InWorld(x, y, 2)) return;
        if (selections.TryGetValue(index, out var s) && (s.Next != 0 || s.Inspect) &&
            s.Actor == p && Ready(p, world) && s.Account == p.Account.ID && s.World == Id(world))
        {
            e.HandleMode = PacketHandleMode.Cancel;
            e.StopPropagation = true;
            p.SendTileSquareCentered(x, y, 4);
            if (Math.Abs(p.TileX - x) > 32 || Math.Abs(p.TileY - y) > 32) return;
            var selected = s.Inspect ? s with { Inspect = false } : s.Next == 1
                ? s with { First = new(x,y), Next = 0 } : s with { Second = new(x,y), Next = 0 };
            if (!selections.TryUpdate(index, selected, s)) return;
            if (s.Inspect)
                p.SendInfoMessage(book.At(s.World, x, y) is { } h ? $"房屋 {h.Name} · {h.Map}" : "此处没有房屋。");
            else
                p.SendInfoMessage($"已选第 {s.Next} 个角 ({x}, {y})。" +
                    (selected.First != null && selected.Second != null ? "使用 /h add 屋名 圈地。" :
                    $"使用 /h c {3 - s.Next} 选择另一个角。"));
            return;
        }
        if (!Blocked(world, p, x, y)) return;
        e.HandleMode = PacketHandleMode.Cancel;
        e.StopPropagation = true;
        p.SendTileSquareCentered(x, y, 4);
    }

    void LazyAPI.IRegionHandlers.Square(ref ReceivePacketEvent<TileSquare> e)
    {
        var data = e.Packet.Data;
        var world = e.Server;
        var p = TShock.Players[e.Who];
        int x = data.TilePosX, y = data.TilePosY;
        if (!running || !world.WorldGen.InWorld(x, y, 1)) return;
        var rect = new Plot(x, y, x + data.Width - 1, y + data.Height - 1);
        var id = Id(world);
        if (!book.AnyDenied(id, rect, h => MayEdit(h, p, world))) return;
        e.HandleMode = PacketHandleMode.Cancel;
        e.StopPropagation = true;
        p?.SendTileSquareCentered(x, y, 8);
    }

    void LazyAPI.IRegionHandlers.Door(ref ReceivePacketEvent<ChangeDoor> e)
    {
        if (!Blocked(e.Server, TShock.Players[e.Who], e.Packet.Position.X, e.Packet.Position.Y)) return;
        e.HandleMode = PacketHandleMode.Cancel;
        e.StopPropagation = true;
        TShock.Players[e.Who]?.SendTileSquareCentered(e.Packet.Position.X, e.Packet.Position.Y, 8);
    }
    void LazyAPI.IRegionHandlers.Switch(ref ReceivePacketEvent<HitSwitch> e)
    {
        if (!Blocked(e.Server, TShock.Players[e.Who], e.Packet.Position.X, e.Packet.Position.Y)) return;
        e.HandleMode = PacketHandleMode.Cancel;
        e.StopPropagation = true;
    }
    void LazyAPI.IRegionHandlers.Liquid(ref ReceivePacketEvent<LiquidUpdate> e)
    {
        if (!Blocked(e.Server, TShock.Players[e.Who], e.Packet.TileX, e.Packet.TileY)) return;
        e.HandleMode = PacketHandleMode.Cancel;
        e.StopPropagation = true;
        TShock.Players[e.Who]?.SendTileSquareCentered(e.Packet.TileX, e.Packet.TileY, 4);
    }
    void LazyAPI.IRegionHandlers.ChestOpen(ref ReceivePacketEvent<RequestChestOpen> e)
    {
        if (!Blocked(e.Server, TShock.Players[e.Who], e.Packet.Position.X, e.Packet.Position.Y)) return;
        e.HandleMode = PacketHandleMode.Cancel;
        e.StopPropagation = true;
    }
    void LazyAPI.IRegionHandlers.ChestItem(ref ReceivePacketEvent<SyncChestItem> e)
    {
        int i = e.Packet.ChestSlot;
        var chests = e.Server.Main.chest;
        if ((uint)i >= chests.Length || chests[i] is not { } chest || !Blocked(e.Server, TShock.Players[e.Who], chest.x, chest.y)) return;
        e.HandleMode = PacketHandleMode.Cancel;
        e.StopPropagation = true;
    }
}
