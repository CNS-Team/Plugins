using System.Collections.Immutable;
using System.Diagnostics;
using LazyAPI.Utility;
using UnifierTSL;
using UnifierTSL.Plugins;
using UnifierTSL.Events.Core;
using UnifierTSL.Events.Handlers;

namespace LazyAPI;

[PluginMetadata("LazyAPI", "1.1.4", "cc004 & members of UnrealMultiple, Pigeon-X", "LazyAPI for UTSL")]
public sealed class TimingPlugin : BasePlugin
{
    public override int InitializationOrder => 4;
    private volatile bool running;
    private long lastTick;
    private int advancing;

    public override Task InitializeAsync(IPluginConfigRegistrar registrar,
        ImmutableArray<PluginInitInfo> previous, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (running) throw new InvalidOperationException("LazyAPI is already running.");
        lastTick = ClockTick();
        running = true;
        UnifierApi.EventHub.Game.PostUpdate.Register(OnTick, HandlerPriority.Normal);
        UnifierApi.EventHub.Game.IdleUpdate.Register(OnTick, HandlerPriority.Normal);
        return Task.CompletedTask;
    }

    private static long ClockTick() => (long)(Stopwatch.GetTimestamp() * (60d / Stopwatch.Frequency));

    private void OnTick(ref ReadonlyNoCancelEventArgs<ServerEvent> args)
    {
        if (!running) return;
        // One clock for the whole process. Follow the first running world through idle and handover.
        foreach (var world in UnifiedServerCoordinator.Servers)
        {
            if (!world.IsRunning || world.Netplay.Disconnect) continue;
            if (!ReferenceEquals(world, args.Content.Server) || Interlocked.Exchange(ref advancing, 1) != 0) return;
            try
            {
                long now = ClockTick();
                long due = Math.Min(4, now - lastTick);
                lastTick = now;
                for (long i = 0; running && i < due; i++)
                    TimingUtils.Advance(error => UnifierApi.Logger.Error($"LazyAPI scheduled action failed: {error}"));
            }
            finally { Volatile.Write(ref advancing, 0); }
            return;
        }
    }

    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        if (!running) return Task.CompletedTask;
        running = false;
        UnifierApi.EventHub.Game.PostUpdate.UnRegister(OnTick);
        UnifierApi.EventHub.Game.IdleUpdate.UnRegister(OnTick);
        TimingUtils.Clear();
        return Task.CompletedTask;
    }

    public override ValueTask DisposeAsync(bool isDisposing) =>
        isDisposing ? new ValueTask(ShutdownAsync()) : ValueTask.CompletedTask;
}
