using Terraria;
using TrProtocol.NetPackets;
using TShockAPI;
using TShockAPI.Hooks;
using UnifiedServerProcess;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;
using HouseRegion;

namespace LazyAPI;

public interface IRegionHandlers
{
    void Changed(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> e);
    void Left(ref ReadonlyNoCancelEventArgs<LeaveEvent> e);
    void Handle(CommandArgs args);
    void Packet(On.Terraria.MessageBuffer.orig_GetData_RootContext_int_int_refInt32 orig,
        MessageBuffer self, RootContext root, int start, int length, out int type);
    void Kill(On.Terraria.WorldGenSystemContext.orig_KillTile orig, WorldGenSystemContext self,
        int x, int y, bool fail, bool effectOnly, bool noItem);
    void Wall(On.Terraria.WorldGenSystemContext.orig_KillWall orig, WorldGenSystemContext self,
        int x, int y, bool fail);
    void OnBuild(PlayerHasBuildPermissionEventArgs e);
    void Tile(ref ReceivePacketEvent<TileChange> e);
    void Square(ref ReceivePacketEvent<TileSquare> e);
    void Door(ref ReceivePacketEvent<ChangeDoor> e);
    void Switch(ref ReceivePacketEvent<HitSwitch> e);
    void Liquid(ref ReceivePacketEvent<LiquidUpdate> e);
    void ChestOpen(ref ReceivePacketEvent<RequestChestOpen> e);
    void ChestItem(ref ReceivePacketEvent<SyncChestItem> e);
}

// Keep both the live book and packet registrations in the resident assembly.
// Hot replacement must never create an empty protection set or re-read a different map.
public abstract class RegionDispatch : DispatchPlugin<IRegionHandlers>
{
    protected sealed override bool WaitFor(string name) => name is "TShock" or "EdgeStitch";
    private static Command? command;
    internal static Book? SharedBook { get; private set; }
    protected sealed override void InitializeStorage()
    {
        string path=Path.Combine(TShock.SavePath,"HouseRegion");
        Directory.CreateDirectory(path);
        SharedBook ??= new Book(Path.Combine(path,"houses.json"));
    }
    protected sealed override void ValidateExisting()
    {
        if(SharedBook is null || !SharedBook.MatchesDisk())throw new InvalidDataException("房屋记录已变化，请核对后重试。");
    }
    private protected sealed override void Install()
    {
        try{
            command=new Command(Handle,"h","house"){AllowServer=false,HelpText="三图房屋帮助 /h help"};
            TShockAPI.Commands.ChatCommands.Add(command);
            UnifierApi.EventHub.Coordinator.PostServerTransfer.Register(Changed, HandlerPriority.Normal);
            UnifierApi.EventHub.Netplay.LeaveEvent.Register(Left, HandlerPriority.Normal);
            Bind();
        }catch{ Uninstall();throw; }
    }
    private protected sealed override void Uninstall()
    {
        Unbind();
        UnifierApi.EventHub.Coordinator.PostServerTransfer.UnRegister(Changed);
        UnifierApi.EventHub.Netplay.LeaveEvent.UnRegister(Left);
        if(command!=null)TShockAPI.Commands.ChatCommands.Remove(command);
        command=null;
        SharedBook=null;
    }
    private static void Bind()
    {
        PlayerHooks.PlayerHasBuildPermission += OnBuild;
        NetPacketHandler.Register<TileChange>(Tile, HandlerPriority.VeryHigh);
        NetPacketHandler.Register<TileSquare>(Square, HandlerPriority.VeryHigh);
        NetPacketHandler.Register<ChangeDoor>(Door, HandlerPriority.VeryHigh);
        NetPacketHandler.Register<HitSwitch>(Switch, HandlerPriority.VeryHigh);
        NetPacketHandler.Register<RequestChestOpen>(ChestOpen, HandlerPriority.VeryHigh);
        NetPacketHandler.Register<SyncChestItem>(ChestItem, HandlerPriority.VeryHigh);
        NetPacketHandler.Register<LiquidUpdate>(Liquid, HandlerPriority.VeryHigh);
        On.Terraria.MessageBuffer.GetData_RootContext_int_int_refInt32 += Packet;
        On.Terraria.WorldGenSystemContext.KillTile += Kill;
        On.Terraria.WorldGenSystemContext.KillWall += Wall;
    }

    private static void Unbind()
    {
        PlayerHooks.PlayerHasBuildPermission -= OnBuild;
        NetPacketHandler.UnRegister<TileChange>(Tile);
        NetPacketHandler.UnRegister<TileSquare>(Square);
        NetPacketHandler.UnRegister<ChangeDoor>(Door);
        NetPacketHandler.UnRegister<HitSwitch>(Switch);
        NetPacketHandler.UnRegister<RequestChestOpen>(ChestOpen);
        NetPacketHandler.UnRegister<SyncChestItem>(ChestItem);
        NetPacketHandler.UnRegister<LiquidUpdate>(Liquid);
        On.Terraria.MessageBuffer.GetData_RootContext_int_int_refInt32 -= Packet;
        On.Terraria.WorldGenSystemContext.KillTile -= Kill;
        On.Terraria.WorldGenSystemContext.KillWall -= Wall;
    }


    private static void Changed(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.Changed(ref e); } finally { Slot.Exit(); }
    }
    private static void Left(ref ReadonlyNoCancelEventArgs<LeaveEvent> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.Left(ref e); } finally { Slot.Exit(); }
    }
    private static void Handle(CommandArgs args)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.Handle(args); } finally { Slot.Exit(); }
    }
    private static void Packet(On.Terraria.MessageBuffer.orig_GetData_RootContext_int_int_refInt32 orig,
        MessageBuffer self, RootContext root, int start, int length, out int type)
    {
        if(Slot.Enter() is not { } current) { orig(self, root, start, length, out type); return; }
        try { current.Packet(orig, self, root, start, length, out type); } finally { Slot.Exit(); }
    }
    private static void Kill(On.Terraria.WorldGenSystemContext.orig_KillTile orig, WorldGenSystemContext self,
        int x, int y, bool fail, bool effectOnly, bool noItem)
    {
        if(Slot.Enter() is not { } current) { orig(self, x, y, fail, effectOnly, noItem); return; }
        try { current.Kill(orig, self, x, y, fail, effectOnly, noItem); } finally { Slot.Exit(); }
    }
    private static void Wall(On.Terraria.WorldGenSystemContext.orig_KillWall orig, WorldGenSystemContext self,
        int x, int y, bool fail)
    {
        if(Slot.Enter() is not { } current) { orig(self, x, y, fail); return; }
        try { current.Wall(orig, self, x, y, fail); } finally { Slot.Exit(); }
    }
    private static void OnBuild(PlayerHasBuildPermissionEventArgs e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.OnBuild(e); } finally { Slot.Exit(); }
    }
    private static void Tile(ref ReceivePacketEvent<TileChange> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.Tile(ref e); } finally { Slot.Exit(); }
    }
    private static void Square(ref ReceivePacketEvent<TileSquare> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.Square(ref e); } finally { Slot.Exit(); }
    }
    private static void Door(ref ReceivePacketEvent<ChangeDoor> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.Door(ref e); } finally { Slot.Exit(); }
    }
    private static void Switch(ref ReceivePacketEvent<HitSwitch> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.Switch(ref e); } finally { Slot.Exit(); }
    }
    private static void Liquid(ref ReceivePacketEvent<LiquidUpdate> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.Liquid(ref e); } finally { Slot.Exit(); }
    }
    private static void ChestOpen(ref ReceivePacketEvent<RequestChestOpen> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.ChestOpen(ref e); } finally { Slot.Exit(); }
    }
    private static void ChestItem(ref ReceivePacketEvent<SyncChestItem> e)
    {
        if(Slot.Enter() is not { } current) { return; }
        try { current.ChestItem(ref e); } finally { Slot.Exit(); }
    }
}
