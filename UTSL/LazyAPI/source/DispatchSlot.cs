namespace LazyAPI;

// The shared module owns the registration. Only a handler snapshot crosses the
// plugin boundary. Never hold the publication lock while executing game code.
internal sealed class DispatchSlot<T> where T : class
{
    private readonly object sync = new();
    private Guid owner;
    private T? current;
    private int executing;
    private Func<bool>? canRetire;

    internal bool IsCurrent(T instance) => ReferenceEquals(Volatile.Read(ref current), instance);

    internal T? Enter()
    {
        lock(sync)
        {
            if(current != null) executing++;
            return current;
        }
    }

    internal void Exit() { lock(sync) executing--; }

    internal bool Idle(Guid id)
    {
        lock (sync) return id != Guid.Empty && owner == id && executing == 0 && (canRetire?.Invoke() ?? true);
    }

    internal void Publish(Guid expected, Guid replacement, T callbacks, Action install, Func<bool>? ready = null, Func<bool>? candidateCurrent = null)
    {
        ArgumentNullException.ThrowIfNull(callbacks);
        lock (sync)
        {
            if (replacement == Guid.Empty || expected == replacement || owner != expected || executing != 0 || canRetire?.Invoke() == false)
                throw new InvalidOperationException("插件正在处理请求或运行版本已改变。");
            if (owner != Guid.Empty && candidateCurrent?.Invoke() == false)
                throw new InvalidOperationException("候选准备期间配置或运行状态已变化。请重新预检。");
            if (owner == Guid.Empty) install();
            current = callbacks;
            owner = replacement;
            canRetire = ready;
        }
    }

    internal void Restore(Guid id, Guid candidate, T callbacks, Func<bool>? ready = null)
    {
        lock (sync)
        {
            if (owner == id) return;
            if (id == Guid.Empty || candidate == Guid.Empty || owner != candidate)
                throw new InvalidOperationException("回退目标与当前插件不一致。");
            // An already admitted request retains its snapshot until it returns.
            // Never replay it on the old plugin.
            current = callbacks;
            owner = id;
            canRetire = ready;
        }
    }

    internal bool Release(Guid id)
    {
        lock (sync)
        {
            if (id == Guid.Empty || owner != id) return false;
            current = null;
            canRetire = null;
            owner = Guid.Empty;
            return true;
        }
    }

    internal TResult Invoke<TResult>(Func<T, TResult> invoke, TResult unavailable)
    {
        var snapshot = Enter();
        if (snapshot == null) return unavailable;
        try { return invoke(snapshot); }
        finally { Exit(); }
    }
}
