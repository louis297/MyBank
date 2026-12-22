namespace MyBank.Contract.Tests;

/// <summary>Waiting like a client (CH3 R32): a test does not know when intake has run, so it pulls until what it waits for is there.</summary>
public static class Waiting
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Pulls, with a short pause between two pulls, until the test finds what it waits for, and gives back what the last
    /// pull got. Throws a <see cref="TimeoutException"/> with what it last got when the time is over.
    /// </summary>
    public static Task<Pulled> PullUntil(this ReferenceConsumer consumer, Func<Pulled, bool> there, int? limit = null, TimeSpan? within = null) =>
        throw new NotImplementedException();
}
