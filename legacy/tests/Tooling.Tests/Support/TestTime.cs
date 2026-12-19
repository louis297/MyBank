namespace MyBank.Legacy.Tooling.Tests;

/// <summary>A <see cref="TimeProvider"/> whose time moves only when the test moves it. No test sleeps.</summary>
public sealed class TestTime : TimeProvider
{
    private readonly object _gate = new();
    private readonly List<TestTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 12, 19, 0, 0, 0, TimeSpan.Zero);
    private long _ticks;

    /// <summary>How much time the test has moved on.</summary>
    public TimeSpan Elapsed => TimeSpan.FromTicks(_ticks);

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public override long GetTimestamp() => Interlocked.Read(ref _ticks);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new TestTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    /// <summary>Moves the time on, firing every timer that falls due on the way, in order.</summary>
    public void Advance(TimeSpan by)
    {
        var end = Elapsed + by;
        while (true)
        {
            TestTimer? next;
            lock (_gate)
            {
                next = _timers.Where(timer => timer.Due is { } due && due <= end).MinBy(timer => timer.Due);
                if (next is null)
                {
                    break;
                }

                MoveTo(next.Due!.Value);
                next.Fired();
            }

            next.Callback(next.State);
        }

        lock (_gate)
        {
            MoveTo(end);
        }
    }

    /// <summary>
    /// Moves the time on a step at a time, letting the code under test run between steps, until
    /// <paramref name="done"/> is complete or <paramref name="limit"/> has passed.
    /// </summary>
    public async Task RunUntil(Task done, TimeSpan step, TimeSpan limit)
    {
        await Settle(done);
        var start = Elapsed;
        while (!done.IsCompleted && Elapsed - start < limit)
        {
            Advance(step);
            await Settle(done);
        }
    }

    /// <summary>Lets work that is ready to run finish, without moving the time.</summary>
    public static async Task Settle(Task done)
    {
        for (var i = 0; i < 50 && !done.IsCompleted; i++)
        {
            await Task.Delay(1);
        }
    }

    private void MoveTo(TimeSpan elapsed)
    {
        _now += elapsed - Elapsed;
        Interlocked.Exchange(ref _ticks, elapsed.Ticks);
    }

    private sealed class TestTimer(TestTime time, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan _period;

        public TimeSpan? Due { get; private set; }

        public TimerCallback Callback { get; } = callback;

        public object? State { get; } = state;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (time._gate)
            {
                _period = period;
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : time.Elapsed + dueTime;
                if (!time._timers.Contains(this))
                {
                    time._timers.Add(this);
                }
            }

            return true;
        }

        public void Fired() =>
            Due = _period == Timeout.InfiniteTimeSpan || _period == TimeSpan.Zero ? null : Due + _period;

        public void Dispose()
        {
            lock (time._gate)
            {
                time._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
