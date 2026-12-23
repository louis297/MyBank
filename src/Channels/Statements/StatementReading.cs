using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Statements;

/// <summary>What reading the statement of a date answered (CH8 R24 and R25).</summary>
public abstract record ReadStatementOutcome
{
    private ReadStatementOutcome()
    {
    }

    /// <summary>The date has ended for the feed, and this is its statement.</summary>
    public sealed record Ended(Statement Of) : ReadStatementOutcome;

    /// <summary>The caller may not use the account, or it has no feed. It does not say which (CH3 R17).</summary>
    public sealed record UnknownAccount : ReadStatementOutcome;

    /// <summary>The date is before the feed's first statement.</summary>
    public sealed record UnknownStatement : ReadStatementOutcome;

    /// <summary>The date has not ended for the feed. It does not say which date is open.</summary>
    public sealed record NotReady : ReadStatementOutcome;

    /// <summary>The date has not ended for the feed, and the feed is stopped. It says not why, and not since when.</summary>
    public sealed record Stopped : ReadStatementOutcome;
}

/// <summary>
/// The use case that reads the statement of an account for a business date (CH8 R24 to R26), from the channels module
/// schema alone. It makes at most three reads. It opens no transaction, takes no lock, and is given no backend.
/// </summary>
public sealed class StatementReading(ModuleContexts<ChannelsDbContext> contexts)
{
    /// <summary>The statement of the date. The caller is a corporate customer, by its id (CH7 R11).</summary>
    public async Task<ReadStatementOutcome> Read(string caller, AccountNumber account, BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();

        // The first read gives the next statement date. Every statement day before it was committed with it or earlier, and
        // neither a day nor an entry of one can change, so the other reads need no transaction (R26).
        var feed = await AccountReading.FeedOf(context, caller, account, cancellationToken);
        if (feed is null)
        {
            return new ReadStatementOutcome.UnknownAccount();
        }

        if (feed.NextStatementDate is not { } next || date >= next)
        {
            return feed.StoppedSince is null ? new ReadStatementOutcome.NotReady() : new ReadStatementOutcome.Stopped();
        }

        var day = await context.StatementDays.AsNoTracking()
            .SingleOrDefaultAsync(row => row.FeedId == feed.FeedId && row.StatementDate == date, cancellationToken);
        if (day is null)
        {
            return new ReadStatementOutcome.UnknownStatement();
        }

        var entries = await context.StatementEntries.AsNoTracking()
            .Where(entry => entry.FeedId == feed.FeedId && entry.SequenceNumber > day.AfterSequenceNumber && entry.SequenceNumber <= day.LastSequenceNumber)
            .OrderBy(entry => entry.SequenceNumber)
            .ToListAsync(cancellationToken);
        return new ReadStatementOutcome.Ended(Statement.Of(
            account,
            new StatementDay(day.StatementDate, day.StatementId, day.AfterSequenceNumber, day.LastSequenceNumber, day.OpeningBalance, day.ClosingBalance, day.EndedAt),
            entries.ConvertAll(entry => new StatedEntry(FeedReading.Served(entry), StoreWords.OriginOf(entry.MadeFrom)))));
    }
}
