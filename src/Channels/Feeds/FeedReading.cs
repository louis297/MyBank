using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Feeds;

/// <summary>What reading one page of a feed answered (CH3 R17 to R21).</summary>
public abstract record ReadFeedOutcome
{
    private ReadFeedOutcome()
    {
    }

    /// <summary>A page, and the time of the feed's last check that agreed, or null when none has (R26).</summary>
    public sealed record Page(FeedPage Of, DateTimeOffset? LastAgreedCheckAt) : ReadFeedOutcome;

    /// <summary>The caller may not use the account, or it has no feed. It does not say which (R17).</summary>
    public sealed record UnknownAccount : ReadFeedOutcome;

    /// <summary>The cursor is none that the bank can use for this account (R19).</summary>
    public sealed record UnknownCursor : ReadFeedOutcome;
}

/// <summary>
/// The use case that reads one page of an account's feed (CH3 R16 to R24), from the channels module schema alone. It
/// makes at most three reads. It opens no transaction, takes no lock, and is given no backend.
/// </summary>
public sealed class FeedReading(ModuleContexts<ChannelsDbContext> contexts, ILogger<FeedReading> logger)
{
    /// <summary>
    /// The page after the cursor, or from the start when there is none. The caller is the name of the credential that
    /// the request presented: a corporate customer's id, or the name of nobody (R11).
    /// </summary>
    public Task<ReadFeedOutcome> Read(string caller, AccountNumber account, string? cursor, int limit, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{contexts} {logger}");
}
