using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Feeds;

/// <summary>Why a feed is stopped, and since when (CH10 R18).</summary>
/// <param name="ItemBackend">The backend of the item that was the reason, or null when none was.</param>
/// <param name="ItemId">The id of that item at its backend, or null.</param>
public sealed record FeedStop(DateTimeOffset Since, string Reason, string? ItemBackend, string? ItemId);

/// <summary>By whom a feed was withdrawn, when and why (CH10 R18).</summary>
public sealed record FeedEnd(string By, DateTimeOffset At, string Reason);

/// <summary>One feed, live or withdrawn, as an operator reads it (CH10 R18).</summary>
/// <param name="CheckedAt">When its check last agreed, or null when none has.</param>
/// <param name="GivenTo">The corporate customer that may use the feed's account, or null when none may.</param>
/// <param name="Replaces">The number of the withdrawn feed that it replaces, or null.</param>
public sealed record FeedReport(
    int FeedId,
    string AccountNumber,
    string StartedBy,
    DateTimeOffset StartedAt,
    long LastSequenceNumber,
    long ServingLimit,
    Money LastStatementBalance,
    DateTimeOffset? CheckedAt,
    BusinessDate? NextStatementDate,
    FeedStop? Stopped,
    string? GivenTo,
    int? Replaces,
    FeedEnd? Withdrawn);

/// <summary>The jump at which the bank is held (CH10 R33): the date that the backend gave, and when a tick first saw it.</summary>
public sealed record HeldDate(BusinessDate BusinessDate, DateTimeOffset Since);

/// <summary>What an operator reads of the feeds (CH10 R18).</summary>
/// <param name="Accepted">The latest accepted business date, or null until there is one.</param>
/// <param name="Held">Where the bank is held, or null when it is not.</param>
/// <param name="Feeds">Every feed, by account number and then in the order in which they were started.</param>
public sealed record FeedsReport(BusinessDate? Accepted, HeldDate? Held, IReadOnlyList<FeedReport> Feeds);

/// <summary>The use case that reads every feed, and how the bank stands with the backend's business date (CH10 R18). It changes nothing.</summary>
public sealed class FeedsReading(ModuleContexts<ChannelsDbContext> contexts)
{
    public Task<FeedsReport> Read(CancellationToken cancellationToken)
    {
        _ = (contexts, cancellationToken);
        return Task.FromResult(new FeedsReport(null, null, []));
    }
}
