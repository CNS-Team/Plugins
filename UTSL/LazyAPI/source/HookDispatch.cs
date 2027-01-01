using TShockAPI;

namespace LazyAPI;

// One closed type per plugin, all defined in LazyAPI. The registration table
// must contain only resident delegates, never a delegate to a replaceable DLL.
public abstract class HookDispatch<T> : DispatchPlugin<T> where T : HookDispatch<T>
{
    private static readonly Stack<Action> removals = new();
    protected bool IsPublished => Slot.IsCurrent((T)this);
    private static long revision;
    private long prepared;
    protected static void Changed() => Interlocked.Increment(ref revision);
    // Compare effective settings only during prepare. Never read files in packet or frame hooks.
    protected virtual string? EffectiveSettings => null;
    protected virtual void LoadCandidate() { }
    protected sealed override void ValidateExisting()
    {
        if (prepared != 0) return;
        var start = Volatile.Read(ref revision);
        LoadCandidate();
        var candidate = EffectiveSettings;
        if (!Slot.Invoke(active => active.EffectiveSettings == candidate, false))
            throw new InvalidOperationException("候选配置与运行设置不一致。请先核对配置。");
        prepared = start;
    }
    protected sealed override bool CandidateCurrent() => prepared == Volatile.Read(ref revision);
    protected sealed override T CreateHandlers() => (T)this;
    private protected abstract void Attach();
    private protected virtual void ClearState() { }

    private protected static void Bind(Action subscribe, Action remove)
    {
        subscribe();
        removals.Push(remove);
    }
    private protected static void Keep(Action remove) => removals.Push(remove);
    private protected static void Register(Command command) =>
        Bind(() => TShockAPI.Commands.ChatCommands.Add(command), () => TShockAPI.Commands.ChatCommands.Remove(command));

    private protected sealed override void Install()
    {
        revision = 1;
        try { Attach(); }
        catch { Uninstall(); throw; }
    }

    private protected sealed override void Uninstall()
    {
        List<Exception>? failures = null;
        while (removals.TryPop(out var remove))
        {
            try { remove(); }
            catch (Exception e) { (failures ??= []).Add(e); }
        }
        ClearState();
        if (failures != null) throw new AggregateException(failures);
    }

    // No heap allocation and no publication lock held during the callback.
    private protected readonly ref struct Lease
    {
        public T? Handler { get; }
        public Lease() => Handler = Slot.Enter();
        public void Dispose() { if (Handler != null) Slot.Exit(); }
    }
}
