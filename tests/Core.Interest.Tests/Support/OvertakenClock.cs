namespace MyBank.Core.Interest.Tests.Support;

/// <summary>
/// The clock of a use case that others overtake a number of times. A use case reads the clock once in each of its runs, after it has read what is there and before it
/// writes. In each of its first runs, another request is made at that moment, and has committed when the use case goes on.
/// </summary>
public sealed class OvertakenClock(TimeProvider clock, int times, Func<Task> another) : TimeProvider
{
    private int _reads;

    public override DateTimeOffset GetUtcNow()
    {
        if (Interlocked.Increment(ref _reads) <= times)
        {
            Task.Run(another).GetAwaiter().GetResult();
        }

        return clock.GetUtcNow();
    }
}
