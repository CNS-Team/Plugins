namespace Pigeon.Rewards;

// One lease per command, including all continuations. Never block a world dispatcher.
internal sealed class RewardActivity
{
    private int count = -1;
    internal bool Idle => Volatile.Read(ref count) == 0;
    internal bool Closed => Volatile.Read(ref count) < 0;

    internal void Open()
    {
        if (Interlocked.CompareExchange(ref count, 0, -1) != -1)
            throw new InvalidOperationException("礼包插件已启用。");
    }

    internal bool TryClose() => Interlocked.CompareExchange(ref count, -1, 0) <= 0;

    internal IDisposable? Enter()
    {
        int seen;
        do
        {
            seen = Volatile.Read(ref count);
            if (seen < 0) return null;
        } while (Interlocked.CompareExchange(ref count, seen + 1, seen) != seen);
        return new Lease(this);
    }

    private sealed class Lease(RewardActivity owner) : IDisposable
    {
        private RewardActivity? activity = owner;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref activity, null) is { } active)
                Interlocked.Decrement(ref active.count);
        }
    }
}
