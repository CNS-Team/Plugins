using System.Runtime.CompilerServices;
using UnifierTSL;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;
using UnifierTSL.Servers;

namespace EdgeStitch.Core;

internal sealed class SyncPulse : IDisposable
{
    private sealed class Clock { public long Next, NextWarning; }
    private readonly ConditionalWeakTable<ServerContext, Clock> clocks = new();
    private readonly EdgeTransferManager manager;
    private readonly WorldSync sync;
    private volatile bool stopped;

    public SyncPulse(EdgeTransferManager manager, WorldSync sync)
    {
        this.manager = manager;
        this.sync = sync;
        UnifierApi.EventHub.Game.PostUpdate.Register(Pulse, HandlerPriority.Normal);
        UnifierApi.EventHub.Game.IdleUpdate.Register(Pulse, HandlerPriority.Normal);
    }

    private void Pulse(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        var server = args.Content.Server;
        var cfg = manager.Config;
        if (stopped || !cfg.Enabled || !cfg.SyncEnabled || !server.IsRunning) return;
        var clock = clocks.GetValue(server, static _ => new Clock());
        long now = Environment.TickCount64;
        if (now < clock.Next) return;
        clock.Next = now + 250;
        if (!cfg.WorldChain.Contains(server.Name, StringComparer.OrdinalIgnoreCase)) return;
        try { sync.Tick(server, cfg); }
        catch (Exception ex)
        {
            if (now < clock.NextWarning) return;
            clock.NextWarning = now + 30000;
            UnifierApi.Logger.Warning($"[EdgeStitch] {server.Name} 同步失败：{ex.Message}");
        }
    }

    public void Dispose()
    {
        stopped = true;
        UnifierApi.EventHub.Game.PostUpdate.UnRegister(Pulse);
        UnifierApi.EventHub.Game.IdleUpdate.UnRegister(Pulse);
        clocks.Clear();
    }
}
