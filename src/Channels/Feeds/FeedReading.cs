using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Payments.Domain;
using MyBank.Platform;
using MyBank.Primitives;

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

    /// <summary>The request is at the serving limit of a feed that is stopped (R22). It says not why, and not since when.</summary>
    public sealed record Stopped : ReadFeedOutcome;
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
    public async Task<ReadFeedOutcome> Read(string caller, AccountNumber account, string? cursor, int limit, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();

        // The first read gives the serving limit and the time of the check as one picture. What the others find at or
        // below that limit can no longer change, so they need no transaction (R24).
        var found = await (
                from feedRow in context.Feeds.AsNoTracking()
                join given in context.CorporateCustomerAccounts on feedRow.FeedId equals given.FeedId
                where feedRow.AccountNumber == account.Text && given.CorporateCustomerId == caller
                select feedRow)
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return new ReadFeedOutcome.UnknownAccount();
        }

        var place = Place.Start(found.FeedId);
        var balance = Money.Zero(found.Currency);
        if (cursor is not null)
        {
            if (!Cursor.TryRead(cursor, out var named) || named.FeedId != found.FeedId || named.SequenceNumber > found.ServingLimit)
            {
                return Unknown(caller, account, cursor);
            }

            if (!named.IsStart)
            {
                var at = await context.StatementEntries.AsNoTracking()
                    .SingleOrDefaultAsync(entry => entry.FeedId == found.FeedId && entry.SequenceNumber == named.SequenceNumber, cancellationToken);
                if (at is null || !string.Equals(at.EntryId, named.EntryId, StringComparison.Ordinal))
                {
                    return Unknown(caller, account, cursor);
                }

                place = named;
                balance = at.StatementBalance;
            }
        }

        // Below the limit a stopped feed is served as any other. At the limit an empty page would say that nothing is
        // new, which nobody has checked (R22).
        if (found.StoppedSince is not null && place.SequenceNumber == found.ServingLimit)
        {
            return new ReadFeedOutcome.Stopped();
        }

        var entries = await context.StatementEntries.AsNoTracking()
            .Where(entry => entry.FeedId == found.FeedId && entry.SequenceNumber > place.SequenceNumber && entry.SequenceNumber <= found.ServingLimit)
            .OrderBy(entry => entry.SequenceNumber)
            .Take(limit)
            .ToListAsync(cancellationToken);
        return new ReadFeedOutcome.Page(FeedPage.Of(found.ServingLimit, place, balance, [.. entries.Select(Served)]), found.LastAgreedCheckAt);
    }

    private ReadFeedOutcome.UnknownCursor Unknown(string caller, AccountNumber account, string cursor)
    {
        logger.LogWarning(
            "The corporate customer {CorporateCustomer} asked for the feed of {Account} with a cursor that is unknown: {Cursor}.",
            caller, account.Text, cursor);
        return new ReadFeedOutcome.UnknownCursor();
    }

    private static ServedEntry Served(StatementEntryRecord entry) => new(
        entry.SequenceNumber,
        entry.EntryId,
        StoreWords.DirectionOf(entry.Direction),
        entry.Amount,
        entry.StatementBalance,
        entry.BookingDate,
        entry.ValueDate,
        StoreWords.KindOf(entry.Kind),
        entry.EndToEndId,
        entry is { CounterpartyName: { } name, CounterpartyAccount: { } account } ? new Counterparty(name, account) : null,
        entry.Reference,
        entry.ReturnOf);
}
