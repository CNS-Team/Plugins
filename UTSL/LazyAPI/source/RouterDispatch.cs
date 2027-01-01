using Rests;
using TShockAPI;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;

namespace LazyAPI;

public delegate void RouterCallback<T>(ref T args) where T : allows ref struct;
public sealed record RouterHandlers(
    RouterCallback<ReadonlyNoCancelEventArgs<ServerEvent>> Tick,
    RouterCallback<ValueEventNoCancelArgs<SwitchJoinServerEvent>> Join,
    RouterCallback<ReadonlyEventArgs<PreServerTransferEvent>> Before,
    RouterCallback<ReadonlyNoCancelEventArgs<PostServerTransferEvent>> After, RestCommandD Probe);

// The event and REST routes remain registered across a router handoff.
public abstract class RouterDispatch : DispatchPlugin<RouterHandlers>
{
    protected sealed override bool WaitFor(string name) => name == "TShock";
    static Rest? registered;
    private protected sealed override void Install()
    {
        var api=TShock.RestApi;
        if(api!=null && !ReferenceEquals(api,registered)){
            api.Register(new SecureRestCommand("/wsr/worldswitch-selftest",Probe,"tshock.rest.useapi"));
            registered=api;
        }
        try{
            UnifierApi.EventHub.Game.PostUpdate.Register(Tick,HandlerPriority.Normal);
            UnifierApi.EventHub.Game.IdleUpdate.Register(Tick,HandlerPriority.Normal);
            UnifierApi.EventHub.Coordinator.SwitchJoinServer.Register(Join,HandlerPriority.Lowest);
            UnifierApi.EventHub.Coordinator.PreServerTransfer.Register(Before,HandlerPriority.Normal);
            UnifierApi.EventHub.Coordinator.PostServerTransfer.Register(After,HandlerPriority.Normal);
        }catch{ Uninstall(); throw; }
    }
    private protected sealed override void Uninstall()
    {
        UnifierApi.EventHub.Game.PostUpdate.UnRegister(Tick);
        UnifierApi.EventHub.Game.IdleUpdate.UnRegister(Tick);
        UnifierApi.EventHub.Coordinator.SwitchJoinServer.UnRegister(Join);
        UnifierApi.EventHub.Coordinator.PreServerTransfer.UnRegister(Before);
        UnifierApi.EventHub.Coordinator.PostServerTransfer.UnRegister(After);
    }
    static object Probe(RestRequestArgs args) => Slot.Invoke<object?>(h=>h.Probe(args),null)
        ?? new RestObject("503"){ Error="路由当前不可用" };
    static void Tick(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        if (Slot.Enter() is not { } handler) return;
        try { handler.Tick(ref args); } finally { Slot.Exit(); }
    }
    static void Join(ref ValueEventNoCancelArgs<SwitchJoinServerEvent> args)
    {
        if (Slot.Enter() is not { } handler) return;
        try { handler.Join(ref args); } finally { Slot.Exit(); }
    }
    static void Before(ref ReadonlyEventArgs<PreServerTransferEvent> args)
    {
        if (Slot.Enter() is not { } handler) return;
        try { handler.Before(ref args); } finally { Slot.Exit(); }
    }
    static void After(ref ReadonlyNoCancelEventArgs<PostServerTransferEvent> args)
    {
        if (Slot.Enter() is not { } handler) return;
        try { handler.After(ref args); } finally { Slot.Exit(); }
    }
}
