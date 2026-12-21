using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Feeds;

/// <summary>What starting a feed answered (CH2 R28).</summary>
public enum StartFeedOutcome
{
    /// <summary>The account had no feed, and now has one.</summary>
    Started,

    /// <summary>The account has a feed in the same currency. Nothing changed.</summary>
    AlreadyStarted,

    /// <summary>The account has a feed in another currency. Nothing changed.</summary>
    CurrencyDiffers,

    /// <summary>The text is no account number. Nothing was read.</summary>
    NotAnAccountNumber,

    /// <summary>The code is no currency the bank knows. Nothing was read.</summary>
    NotACurrency,

    /// <summary>The store did not grant a lock in three runs (R9).</summary>
    TryAgainLater,
}

/// <summary>
/// The use case that starts a feed for an account number and a currency (CH2 R27 and R28), in one transaction of the
/// channels module schema. It asks no backend: intake finds out whether the backend has the account.
/// </summary>
public sealed class FeedStarting(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time)
{
    private readonly ModuleContexts<ChannelsDbContext> _contexts = contexts;
    private readonly TimeProvider _time = time;

    public Task<StartFeedOutcome> Start(string accountNumber, string currency, string operatorName, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
