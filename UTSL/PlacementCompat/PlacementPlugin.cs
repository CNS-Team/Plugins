using System.Collections.Immutable;
using System.Linq.Expressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using MonoMod.Cil;
using Terraria;
using Terraria.DataStructures;
using UnifiedServerProcess;
using UnifierTSL.Plugins;
using Placement = IL.Terraria.TileObjectSystemContext;

namespace PlacementCompat;

[PluginMetadata("PlacementCompat", "1.0.0", "Pigeon-X", "容器与家具放置的多世界上下文兼容")]
public sealed class PlacementPlugin : BasePlugin, IHotReloadPlugin
{
    private bool installed;

    // OTAPI changed the field delegate to (RootContext, int x, ...), but these
    // two call sites still invoke the vanilla six-argument delegate.
    private static void FixCall(ILContext il)
    {
        var field = typeof(PlacementHook).GetField("hook")!;
        var invoke = field.FieldType.GetMethod("Invoke")!;
        if (invoke.GetParameters().Length == 6) return;
        var parameters = invoke.GetParameters();
        if (parameters.Length != 7 || parameters[0].ParameterType != typeof(RootContext) ||
            parameters.Skip(1).Any(p => p.ParameterType != typeof(int)) || invoke.ReturnType != typeof(int))
            throw new InvalidOperationException("未知的放置回调签名");

        var cursor = new ILCursor(il);
        if (!cursor.TryGotoNext(i => i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference m &&
            m.Name == "Invoke" && m.DeclaringType.FullName == "Terraria.DataStructures.PlacementHook/HookFormat"))
            return; // already corrected by the engine or an earlier handler
        var call = cursor.Next!;
        if (!cursor.TryGotoPrev(MoveType.After, i => i.OpCode == OpCodes.Ldfld &&
            i.Operand is FieldReference f && f.Name == field.Name &&
            f.DeclaringType.FullName == typeof(PlacementHook).FullName &&
            f.FieldType.FullName == il.Import(field.FieldType).FullName))
            throw new InvalidOperationException("无法匹配放置回调字段");
        // Pass the struct. MonoMod cannot resolve OTAPI's generated nested
        // delegate name when it is used directly as a call operand.
        cursor.Index--;
        cursor.Remove();
        cursor.Emit(OpCodes.Ldarg_0);
        cursor.Emit(OpCodes.Ldfld, il.Import(typeof(TileObjectSystemContext).GetField("root")!));
        call.OpCode = OpCodes.Call;
        call.Operand = il.Import(typeof(PlacementPlugin).GetMethod(nameof(Invoke))!);
    }

    private delegate int Callback(PlacementHook hook, RootContext world, int x, int y, int type, int style, int direction, int alternate);
    private static readonly Callback Dispatch = CompileCallback();

    // Bind the generated delegate once, without boxing coordinates or retaining any world.
    private static Callback CompileCallback()
    {
        var args = typeof(Callback).GetMethod("Invoke")!.GetParameters()
            .Select(p => Expression.Parameter(p.ParameterType, p.Name)).ToArray();
        var hook = Expression.Field(args[0], "hook");
        var inputs = hook.Type.GetMethod("Invoke")!.GetParameters().Length == 6 ? args.Skip(2) : args.Skip(1);
        return Expression.Lambda<Callback>(Expression.Invoke(hook, inputs), args).Compile();
    }

    public static int Invoke(PlacementHook hook, RootContext world, int x, int y, int type, int style, int direction, int alternate)
        => Dispatch(hook, world, x, y, type, style, direction, alternate);

    private void Attach()
    {
        if (installed) return;
        Placement.CanPlace += FixCall;
        try { Placement.Place += FixCall; }
        catch { Placement.CanPlace -= FixCall; throw; }
        installed = true;
    }

    private void Detach()
    {
        if (!installed) return;
        Placement.Place -= FixCall;
        Placement.CanPlace -= FixCall;
        installed = false;
    }

    public override Task InitializeAsync(IPluginConfigRegistrar configRegistrar, ImmutableArray<PluginInitInfo> priorInitializations,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Attach();
        return Task.CompletedTask;
    }

    public override ValueTask DisposeAsync(bool disposing)
    {
        if (disposing) Detach();
        return ValueTask.CompletedTask;
    }

    public override Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        Detach();
        return Task.CompletedTask;
    }

    public ValueTask<HotReloadExportResult> ExportHotReloadStateAsync(HotReloadExportContext context, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(HotReloadExportResult.Success(new()));
    public Task<HotReloadPrepareResult> PrepareHotReloadAsync(HotReloadPrepareContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(HotReloadPrepareResult.Success());
    public Task<HotReloadActivateResult> ActivateHotReloadAsync(HotReloadActivateContext context, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Attach();
        return Task.FromResult(HotReloadActivateResult.Success());
    }
    public Task<HotReloadAbortResult> ResumeAfterHotReloadAbortAsync(HotReloadAbortContext context, CancellationToken cancellationToken = default)
    {
        Attach();
        return Task.FromResult(HotReloadAbortResult.Success());
    }
}
