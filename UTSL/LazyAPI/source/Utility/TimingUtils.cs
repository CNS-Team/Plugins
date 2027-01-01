using UnifierTSL.Servers;

namespace LazyAPI.Utility;

public static class TimingUtils
{
    private static readonly object gate = new();
    private static readonly PriorityQueue<Action, long> scheduled = new();
    private static long timer;
    private static long generation;
    public static long Timer => System.Threading.Interlocked.Read(ref timer);

    public static void Schedule(int interval, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        long epoch = Interlocked.Read(ref generation);
        int repeatDelay = Math.Max(1, interval);
        void Wrapper()
        {
            action();
            lock (gate)
                if (epoch == generation) Delayed(repeatDelay, Wrapper);
        }

        Delayed(repeatDelay, Wrapper);
    }

    public static void Delayed(int delay, Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (gate)
        {
            scheduled.Enqueue(action, delay + timer);
        }
    }

    public static void Delayed(ServerContext world, int delay, Action action, CancellationToken token = default) =>
        QueueWorldAction(world, delay, action, false, token);

    public static void Schedule(ServerContext world, int interval, Action action, CancellationToken token = default) =>
        QueueWorldAction(world, Math.Max(1, interval), action, true, token);

    private static void QueueWorldAction(ServerContext world, int delay, Action action, bool repeat, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(action);
        long epoch = Interlocked.Read(ref generation);
        bool Active() => epoch == Interlocked.Read(ref generation) && !token.IsCancellationRequested
            && world.IsRunning && !world.Netplay.Disconnect;

        void Run()
        {
            if (!Active()) return;
            action();
            lock (gate)
                if (repeat && Active()) Delayed(delay, Dispatch);
        }

        void Dispatch()
        {
            if (!Active()) return;
            if (world.Dispatcher.CheckAccess()) Run();
            else world.Dispatcher.Post(Run);
        }

        if (!token.IsCancellationRequested) Delayed(delay, Dispatch);
    }

    internal static void Clear()
    {
        lock (gate)
        {
            Interlocked.Increment(ref generation);
            scheduled.Clear();
        }
    }

    internal static void Advance(Action<Exception> onError)
    {
        long epoch = Interlocked.Read(ref generation);
        List<Action>? due = null;
        lock (gate)
        {
            long tick = System.Threading.Interlocked.Increment(ref timer);
            while (scheduled.TryPeek(out var action, out var time) && time <= tick)
            {
                (due ??= new()).Add(action);
                scheduled.Dequeue();
            }
        }

        if (due is null)
        {
            return;
        }

        foreach (Action action in due)
        {
            if (epoch != Interlocked.Read(ref generation)) break;
            try
            {
                action();
            }
            catch (Exception exception)
            {
                onError(exception);
            }
        }
    }
}
