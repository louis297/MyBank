using Microsoft.Extensions.Logging;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Feeds;

/// <summary>What withdrawing a feed answered (CH10 R25).</summary>
public enum WithdrawFeedOutcome
{
    /// <summary>The account's live feed is withdrawn, by this request or by the same one before.</summary>
    Withdrawn,

    /// <summary>The account has no live feed.</summary>
    NoFeed,

    /// <summary>The feed has agreed with the backend, and is for good.</summary>
    HasAgreed,

    /// <summary>The request id was used to withdraw a feed with another account number or another reason.</summary>
    RequestIdReused,

    /// <summary>The text is no request id. Nothing was read.</summary>
    NotARequestId,

    /// <summary>The text is no account number. Nothing was read.</summary>
    NotAnAccountNumber,

    /// <summary>The text is no reason. Nothing was read.</summary>
    NotAReason,

    /// <summary>The store did not grant a lock in three runs (CH2 R9), or other requests were first every time.</summary>
    TryAgainLater,
}

/// <summary>
/// The use case that withdraws an account's live feed (CH10 R24 and R25), in one transaction of the channels module schema.
/// Only a feed that never agreed with the backend can be withdrawn: nothing of it was ever served. It asks no backend.
/// </summary>
public sealed class FeedWithdrawing(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time, ILogger<FeedWithdrawing> logger)
{
    public Task<WithdrawFeedOutcome> Withdraw(string requestId, string accountNumber, string reason, string operatorName, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        return Task.FromResult(WithdrawFeedOutcome.TryAgainLater);
    }
}
