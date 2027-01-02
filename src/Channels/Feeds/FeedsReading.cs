using System.Data;
using Microsoft.EntityFrameworkCore;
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

/// <summary>One carry-over of a feed (CO2 R21): from which backend to which, at which sequence number and business date, when, and by whom.</summary>
public sealed record FeedCarriedOver(string From, string To, long AtSequenceNumber, BusinessDate BusinessDate, DateTimeOffset At, string By);

/// <summary>One feed, live or withdrawn, as an operator reads it (CH10 R18).</summary>
/// <param name="CheckedAt">When its check last agreed, or null when none has.</param>
/// <param name="GivenTo">The corporate customer that may use the feed's account, or null when none may.</param>
/// <param name="Replaces">The number of the withdrawn feed that it replaces, or null.</param>
/// <param name="Backend">The backend that it is in, or null until it has one (CO2 R21).</param>
/// <param name="CarryOvers">Its carry-overs, the first first (CO2 R21).</param>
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
    FeedEnd? Withdrawn,
    string? Backend,
    IReadOnlyList<FeedCarriedOver> CarryOvers);

/// <summary>The jump at which the bank is held (CH10 R33): the date that the backend gave, and when a tick first saw it.</summary>
public sealed record HeldDate(BusinessDate BusinessDate, DateTimeOffset Since);

/// <summary>What an operator reads of the feeds (CH10 R18).</summary>
/// <param name="Accepted">The latest accepted business date, or null until there is one.</param>
/// <param name="Held">Where the bank is held, or null when it is not.</param>
/// <param name="Feeds">Every feed, by account number and then in the order in which they were started.</param>
public sealed record FeedsReport(BusinessDate? Accepted, HeldDate? Held, IReadOnlyList<FeedReport> Feeds);

/// <summary>
/// The use case that reads every feed, and how the bank stands with the backend's business date (CH10 R18). It reads with no
/// lock and changes nothing. Its three statements run in one SNAPSHOT transaction, so that they give one picture (ADR 0002 point 40).
/// </summary>
public sealed class FeedsReading(ModuleContexts<ChannelsDbContext> contexts)
{
    public async Task<FeedsReport> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Snapshot, cancellationToken);
        var accepted = await context.AcceptedBusinessDates.AsNoTracking().OrderByDescending(row => row.BusinessDate).FirstOrDefaultAsync(cancellationToken);
        var held = await context.OpenJump(cancellationToken);
        var rows = await context.Feeds.AsNoTracking()
            .OrderBy(feed => feed.AccountNumber).ThenBy(feed => feed.FeedId)
            .Select(feed => new
            {
                Feed = feed,
                Withdrawal = context.FeedWithdrawals.SingleOrDefault(withdrawal => withdrawal.FeedId == feed.FeedId),
                GivenTo = context.LiveGivings.Where(giving => giving.FeedId == feed.FeedId).Select(giving => giving.CorporateCustomerId).SingleOrDefault(),
                CarryOvers = context.FeedCarryOvers.Where(record => record.FeedId == feed.FeedId).OrderBy(record => record.CarriedOverAt).ToList(),
            })
            .ToListAsync(cancellationToken);
        return new FeedsReport(
            accepted?.BusinessDate,
            held is null ? null : new HeldDate(held.ToDate, held.SeenAt),
            rows.ConvertAll(row => ReportOf(row.Feed, row.Withdrawal, row.GivenTo, row.CarryOvers)));
    }

    /// <summary>The giving of a withdrawn feed lets nobody in, so such a feed is given to nobody.</summary>
    private static FeedReport ReportOf(FeedRecord feed, FeedWithdrawalRecord? withdrawal, string? givenTo, List<FeedCarryOverRecord> carryOvers) => new(
        feed.FeedId,
        feed.AccountNumber,
        feed.StartedBy,
        feed.StartedAt,
        feed.LastSequenceNumber,
        feed.ServingLimit,
        feed.LastStatementBalance,
        feed.LastAgreedCheckAt,
        feed.NextStatementDate,
        feed.StoppedSince is { } since ? new FeedStop(since, feed.StopReason!, feed.StopItemBackend, feed.StopItemId) : null,
        withdrawal is null ? givenTo : null,
        feed.Replaces,
        withdrawal is null ? null : new FeedEnd(withdrawal.WithdrawnBy, withdrawal.WithdrawnAt, withdrawal.Reason),
        feed.Backend,
        carryOvers.ConvertAll(record => new FeedCarriedOver(
            record.FromBackend, record.ToBackend, record.AtSequenceNumber, record.BusinessDate, record.CarriedOverAt, record.CarriedOverBy)));
}
