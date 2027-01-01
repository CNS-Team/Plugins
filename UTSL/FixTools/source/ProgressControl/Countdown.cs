namespace ProgressControl;

/// <summary>One monotonic deadline per manual plan. Only the world update consumes it.</summary>
internal sealed class Countdown
{
    private long deadline;
    private int announced = -1;

    internal bool enable => Volatile.Read(ref deadline) != 0;
    internal int time => Remaining(Volatile.Read(ref deadline), Environment.TickCount64);

    private static int Remaining(long due, long now) =>
        (int)((Math.Max(0, due - now) + 999) / 1000);

    internal void Start(int seconds) => Start(seconds, Environment.TickCount64);
    internal void Start(int seconds, long now)
    {
        announced = -1;
        Interlocked.Exchange(ref deadline, Math.Max(1, now + Math.Max(0, seconds) * 1000L));
    }

    internal void Cancel() => Interlocked.Exchange(ref deadline, 0);

    internal bool TryAdvance(long now, out int seconds)
    {
        long due = Volatile.Read(ref deadline);
        seconds = Remaining(due, now);
        if (due == 0) return false;
        if (seconds == 0) return Interlocked.CompareExchange(ref deadline, 0, due) == due;
        if (announced == seconds) return false;
        announced = seconds;
        return true;
    }
}
