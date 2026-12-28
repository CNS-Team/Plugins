using System.Collections.Immutable;
using Newtonsoft.Json.Linq;
using UnifierTSL.Plugins;

namespace LazyAPI;

// T must be defined in the pinned bridge, never in the replaceable assembly.
// The host calls Shutdown before Activate and Dispose only after promotion.
// Keep forwarding to the old instance until the single publication succeeds.
public abstract class DispatchPlugin<T> : BasePlugin where T : class
{
    private protected static readonly DispatchSlot<T> Slot = new();
    private Guid id;
    private T? handlers;
    private protected abstract void Install();
    private protected abstract void Uninstall();
    protected abstract T CreateHandlers();
    protected virtual bool CanRetire() => true;
    protected virtual void Configure(IPluginConfigRegistrar registrar) { }
    protected virtual void ValidateExisting() { }
    protected virtual void InitializeStorage() { }
    protected virtual Task InitializeColdAsync(IPluginConfigRegistrar registrar, CancellationToken token)
    {
        InitializeStorage();
        return Task.CompletedTask;
    }
    protected virtual bool CandidateCurrent() => true;

    protected virtual bool WaitFor(string name) => false;

    public sealed override async Task InitializeAsync(IPluginConfigRegistrar registrar,
        ImmutableArray<PluginInitInfo> previous, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var init in previous)
            if (WaitFor(init.Plugin.Name)) await init.InitializationTask;
        cancellationToken.ThrowIfCancellationRequested();
        Configure(registrar);
        await InitializeColdAsync(registrar, cancellationToken);
        Publish(Guid.Empty, Guid.NewGuid());
    }

    private void Publish(Guid old, Guid next)
    {
        var callbacks = CreateHandlers();
        Slot.Publish(old, next, callbacks, Install, CanRetire, CandidateCurrent);
        handlers = callbacks;
        id = next;
    }

    public ValueTask<HotReloadExportResult> ExportHotReloadStateAsync(HotReloadExportContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.SchemaVersion != 1)
            return ValueTask.FromResult(HotReloadExportResult.Reject(HotReloadReasonCode.UnsupportedSchema));
        if (!Slot.Idle(id))
            return ValueTask.FromResult(HotReloadExportResult.Reject(HotReloadReasonCode.RejectedByOld, "插件正在处理请求。"));
        return ValueTask.FromResult(HotReloadExportResult.Success(new JObject {
            ["owner"] = id.ToString("N"), ["next"] = Guid.NewGuid().ToString("N")
        }));
    }

    private static Guid ReadId(HotReloadEnvelope envelope, string key)
    {
        if (envelope.SchemaVersion != 1 || !Guid.TryParseExact((string?)envelope.State[key], "N", out var value)
            || value == Guid.Empty) throw new InvalidDataException("插件交接标识无效。");
        return value;
    }

    public Task<HotReloadPrepareResult> PrepareHotReloadAsync(HotReloadPrepareContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var owner = ReadId(context.Envelope, "owner");
        if (owner == ReadId(context.Envelope, "next") || !Slot.Idle(owner))
            return Task.FromResult(HotReloadPrepareResult.Reject(HotReloadReasonCode.RejectedByNew, "插件运行状态已改变。"));
        Configure(context.ConfigRegistrar);
        ValidateExisting();
        return Task.FromResult(HotReloadPrepareResult.Success());
    }

    public Task<HotReloadActivateResult> ActivateHotReloadAsync(HotReloadActivateContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateExisting();
        Publish(ReadId(context.Envelope, "owner"), ReadId(context.Envelope, "next"));
        return Task.FromResult(HotReloadActivateResult.Success());
    }

    public Task<HotReloadAbortResult> ResumeAfterHotReloadAbortAsync(HotReloadAbortContext context,
        CancellationToken cancellationToken = default)
    {
        if (ReadId(context.Envelope, "owner") != id || handlers is null)
            throw new InvalidOperationException("回退实例已经变更。");
        Slot.Restore(id, ReadId(context.Envelope, "next"), handlers, CanRetire);
        return Task.FromResult(HotReloadAbortResult.Success());
    }

    public sealed override Task ShutdownAsync(CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    protected virtual void Retire() { }
    public sealed override ValueTask DisposeAsync(bool disposing)
    {
        if (disposing) { if (Slot.Release(id)) Uninstall(); Retire(); }
        return ValueTask.CompletedTask;
    }
}
