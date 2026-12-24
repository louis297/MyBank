namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>A clock that counts how often it is read. A use case that is run again reads it again.</summary>
public sealed class CountingClock(TimeProvider clock) : TimeProvider
{
    private int _reads;

    public int Reads => _reads;

    public override DateTimeOffset GetUtcNow()
    {
        Interlocked.Increment(ref _reads);
        return clock.GetUtcNow();
    }
}
