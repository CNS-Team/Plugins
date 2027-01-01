using System.Collections.Immutable;
using System.Security.Cryptography;
using LazyAPI;
using Newtonsoft.Json.Linq;
using TShockAPI;
using UnifierTSL.Plugins;

namespace Pigeon.Rewards;

// Linked into each DLL. The concrete entry declares IHotReloadPlugin for UTSL metadata checks.
public abstract class RewardPlugin : LazyPlugin
{
    private const string Busy = "礼包正在领取或执行命令，请稍后重试。";
    private readonly RewardActivity activity = new();
    private IPluginConfigRegistrar? startupRegistrar;
    protected abstract string ConfigPath { get; }
    protected abstract void ValidateExisting();
    protected bool IsHandoff { get; private set; }

    protected IDisposable? BeginRequest() => activity.Enter();

    public sealed override async Task InitializeAsync(IPluginConfigRegistrar registrar,
        ImmutableArray<PluginInitInfo> previous, CancellationToken cancellationToken = default)
    {
        startupRegistrar = registrar;
        await base.InitializeAsync(registrar, previous, cancellationToken);
        activity.Open();
    }

    protected void Publish(Command command)
    {
        // Legacy dispatch enumerates without locking. Publish a fresh list and retract only our instance.
        void Change(bool add)
        {
            while (true)
            {
                var old = Volatile.Read(ref Commands.ChatCommands);
                if (add && Commands.GetRegisteredCommands().Any(other =>
                    other.Names.Intersect(command.Names, StringComparer.OrdinalIgnoreCase).Any()))
                    throw new InvalidOperationException("礼包指令名称已被占用。");
                var next = new List<Command>(old);
                if (add) next.Add(command);
                else if (!next.Remove(command)) return;
                if (ReferenceEquals(Interlocked.CompareExchange(ref Commands.ChatCommands, next, old), old)) return;
            }
        }
        Change(true);
        OnUnload(() => Change(false));
    }

    public sealed override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        if (!activity.TryClose()) throw new InvalidOperationException(Busy);
        return base.ShutdownAsync(cancellationToken);
    }

    private FileStream ReadConfig() => new(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read);
    private static string Digest(Stream file) => Convert.ToHexString(SHA256.HashData(file));

    public ValueTask<HotReloadExportResult> ExportHotReloadStateAsync(HotReloadExportContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.SchemaVersion != 1)
            return ValueTask.FromResult(HotReloadExportResult.Reject(HotReloadReasonCode.UnsupportedSchema));
        if (!activity.Idle)
            return ValueTask.FromResult(HotReloadExportResult.Reject(HotReloadReasonCode.RejectedByOld, Busy));
        using var file = ReadConfig();
        return ValueTask.FromResult(HotReloadExportResult.Success(new JObject { ["config"] = Digest(file) }));
    }

    public Task<HotReloadPrepareResult> PrepareHotReloadAsync(HotReloadPrepareContext context,
        CancellationToken cancellationToken = default)
    {
        if (context.Envelope.SchemaVersion != 1)
            return Task.FromResult(HotReloadPrepareResult.Reject(HotReloadReasonCode.UnsupportedSchema));
        using var file = ReadConfig();
        if (Digest(file) != (string?)context.Envelope.State["config"])
            return Task.FromResult(HotReloadPrepareResult.Reject(HotReloadReasonCode.RejectedByNew, "礼包配置或领取记录已变动。"));
        ValidateExisting();
        return Task.FromResult(HotReloadPrepareResult.Success());
    }

    public async Task<HotReloadActivateResult> ActivateHotReloadAsync(HotReloadActivateContext context,
        CancellationToken cancellationToken = default)
    {
        // The previous assembly may have completed a claim between export and shutdown.
        using var file = ReadConfig();
        if (Digest(file) != (string?)context.Envelope.State["config"])
            return HotReloadActivateResult.Reject(HotReloadReasonCode.RejectedByNew, "领取记录已变动，请重新检查。");
        IsHandoff = true;
        await InitializeAsync(context.ConfigRegistrar, [], cancellationToken);
        return HotReloadActivateResult.Success();
    }

    public async Task<HotReloadAbortResult> ResumeAfterHotReloadAbortAsync(HotReloadAbortContext context,
        CancellationToken cancellationToken = default)
    {
        if (activity.Closed)
        {
            // Always reload the newest durable claims. Never import an earlier ledger.
            using var file = ReadConfig();
            IsHandoff = true;
            await InitializeAsync(startupRegistrar!, [], cancellationToken);
        }
        return HotReloadAbortResult.Success();
    }
}
