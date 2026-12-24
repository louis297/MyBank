namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>
/// The clock of two use cases that a test begins at once (CL3 R16). A use case reads it after it has read what is there and before it
/// writes, so each of the first two to come is held until the other has come too: neither saw anything of the other.
/// </summary>
public sealed class MeetingClock(TimeProvider clock) : TimeProvider, IDisposable
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(30);

    private readonly Barrier _both = new(2);
    private int _reads;

    public override DateTimeOffset GetUtcNow()
    {
        if (Interlocked.Increment(ref _reads) <= 2 && !_both.SignalAndWait(Soon))
        {
            throw new TimeoutException("Only one of the two use cases came to write.");
        }

        return clock.GetUtcNow();
    }

    /// <summary>Begins two pieces of work, each on a thread of its own, and gives what both gave.</summary>
    public static Task<T[]> Both<T>(Func<Task<T>> one, Func<Task<T>> other) => Task.WhenAll(Task.Run(one), Task.Run(other));

    public void Dispose() => _both.Dispose();
}
