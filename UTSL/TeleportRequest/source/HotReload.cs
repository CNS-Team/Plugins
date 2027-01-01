using Newtonsoft.Json.Linq;
using UnifierTSL.Plugins;

namespace TeleportRequest;

public sealed partial class TeleportRequestPlugin : IHotReloadPlugin
{
    private const string Busy = "传送指令、请求或移动尚未结束，请稍后重试。";

    private bool CanSwitch()
    {
        lock (_gate)
            return _incoming.Count == 0 && Volatile.Read(ref _inFlight) == 0;
    }

    // Preferences belong to the current TSPlayer. Requests and world visits never cross assemblies.
    public ValueTask<HotReloadExportResult> ExportHotReloadStateAsync(HotReloadExportContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.SchemaVersion != 1)
            return ValueTask.FromResult(HotReloadExportResult.Reject(HotReloadReasonCode.UnsupportedSchema));
        if (!CanSwitch() || context.RuntimeSnapshot.ActiveConnections != 0 && context.CandidateVersion < new Version(1, 2, 1))
            return ValueTask.FromResult(HotReloadExportResult.Reject(HotReloadReasonCode.RejectedByOld, Busy));
        return ValueTask.FromResult(HotReloadExportResult.Success(new JObject()));
    }

    public Task<HotReloadPrepareResult> PrepareHotReloadAsync(HotReloadPrepareContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.Envelope.SchemaVersion != 1)
            return Task.FromResult(HotReloadPrepareResult.Reject(HotReloadReasonCode.UnsupportedSchema));
        LoadConfig(create: false);
        return Task.FromResult(CanSwitch() ? HotReloadPrepareResult.Success() :
            HotReloadPrepareResult.Reject(HotReloadReasonCode.RejectedByNew, Busy));
    }

    public Task<HotReloadActivateResult> ActivateHotReloadAsync(HotReloadActivateContext context,
        CancellationToken cancellationToken = default)
    {
        if (!CanSwitch())
            return Task.FromResult(HotReloadActivateResult.Reject(HotReloadReasonCode.RejectedByNew, Busy));
        Attach();
        return Task.FromResult(HotReloadActivateResult.Success());
    }

    public Task<HotReloadAbortResult> ResumeAfterHotReloadAbortAsync(HotReloadAbortContext context,
        CancellationToken cancellationToken = default)
    {
        Attach();
        return Task.FromResult(HotReloadAbortResult.Success());
    }
}
