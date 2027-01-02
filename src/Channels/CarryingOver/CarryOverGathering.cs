using System.Data;
using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.CarryingOver;

/// <summary>What steps 2 and 3 of a carry-over found (CO2 R11).</summary>
internal abstract record Gathered
{
    private Gathered()
    {
    }

    /// <summary>A live feed is in a backend that is neither of the two.</summary>
    public sealed record ThirdBackend : Gathered;

    /// <summary>No live feed is in the backend that the feeds leave, and none was carried over from it to the other.</summary>
    public sealed record Nothing : Gathered;

    /// <summary>No live feed is in the backend that the feeds leave, and these were carried over from it to the other, each as its record has it.</summary>
    public sealed record Already(IReadOnlyList<CarryOverFeed> Feeds) : Gathered;

    /// <summary>The feeds of the carry-over, with every reason that stands in its way, and the rows that say so.</summary>
    public sealed record Found(CarryOver CarryOver, IReadOnlyList<FeedToCarryOver> Rows) : Gathered;
}

/// <summary>
/// A live feed in the backend that the feeds leave, as the store had it: its row; its latest check, or none; and whether a carry-over before took it out of the
/// backend that it is to go on in.
/// </summary>
internal sealed record FeedToCarryOver(FeedRecord Feed, BackendBalanceCheckRecord? Check, bool LeftBefore);

/// <summary>
/// What a carry-over and its check both gather (CO2 R11, steps 2 and 3): the feeds, and every reason of R8 to R10. It writes nothing and takes no lock, and no
/// transaction is open while the payments module or the port is asked. An exception from the port leaves it as it is.
/// </summary>
/// <param name="contexts">The channel store.</param>
/// <param name="waiting">What the payments module says of its waiting work (CH10 R20).</param>
/// <param name="backend">The host's backend, or null when it has none.</param>
internal sealed class CarryOverGathering(ModuleContexts<ChannelsDbContext> contexts, WaitingWorkReading waiting, IntakeBackend? backend)
{
    public async Task<Gathered> Gather(string from, string to, CancellationToken cancellationToken)
    {
        var store = await Read(from, to, cancellationToken);
        if (store.InAThird)
        {
            return new Gathered.ThirdBackend();
        }

        if (store.Leaving.Count == 0)
        {
            return store.Already.Count == 0 ? new Gathered.Nothing() : new Gathered.Already(store.Already);
        }

        var arriving = string.Equals(backend?.Activity.Name, to, StringComparison.Ordinal) ? backend : null;
        var work = await waiting.Read(cancellationToken);
        var numbers = new WaitingNumbers(work.Instructions, work.Recalls, work.ClearingBookings);
        var given = arriving is null ? null : await arriving.BusinessDate.CurrentBusinessDate(cancellationToken);
        var feeds = new List<CarryOverFeed>();
        foreach (var row in store.Leaving)
        {
            feeds.Add(FeedOf(row, store.Accepted, arriving is null ? null : await Arrives(arriving.Activity, row.Feed, cancellationToken)));
        }

        return new Gathered.Found(
            new CarryOver(
                ArrivingSideChecked: arriving is not null,
                store.Accepted,
                (given as BusinessDateAnswer.Found)?.Date,
                numbers,
                BankReasons.Of(store.Held, numbers, given, store.Accepted),
                feeds),
            store.Leaving);
    }

    /// <summary>What the store says, as one picture (ADR 0002 point 40).</summary>
    private async Task<Picture> Read(string from, string to, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Snapshot, cancellationToken);
        var leaving = await context.LiveFeeds.AsNoTracking()
            .Where(feed => feed.Backend == from)
            .OrderBy(feed => feed.FeedId)
            .Select(feed => new FeedToCarryOver(
                feed,
                context.BackendBalanceChecks.Where(check => check.FeedId == feed.FeedId).OrderByDescending(check => check.CheckId).FirstOrDefault(),
                context.FeedCarryOvers.Any(record => record.FeedId == feed.FeedId && record.FromBackend == to)))
            .ToListAsync(cancellationToken);
        var already = await context.LiveFeeds.AsNoTracking()
            .Join(
                context.FeedCarryOvers.Where(record => record.FromBackend == from && record.ToBackend == to),
                feed => feed.FeedId,
                record => record.FeedId,
                (feed, record) => new { feed.AccountNumber, Record = record })
            .OrderBy(row => row.Record.FeedId)
            .ToListAsync(cancellationToken);
        return new Picture(
            InAThird: await context.LiveFeeds.AnyAsync(feed => feed.Backend != null && feed.Backend != from && feed.Backend != to, cancellationToken),
            leaving,
            already.ConvertAll(row => AsItsRecordHasIt(row.Record, row.AccountNumber)),
            (await context.AcceptedBusinessDates.AsNoTracking().OrderByDescending(row => row.BusinessDate).FirstOrDefaultAsync(cancellationToken))?.BusinessDate,
            Held: await context.OpenJump(cancellationToken) is not null);
    }

    /// <summary>Reads the account's activity in the backend that the feed goes on in, from its start to its last page (R10). It keeps nothing of the items.</summary>
    private static async Task<Arrival> Arrives(IBackendActivity activity, FeedRecord feed, CancellationToken cancellationToken)
    {
        var account = AccountNumber.Of(feed.AccountNumber);
        IntakePosition? position = null;
        while (true)
        {
            var arrival = Arrival.Of(feed.LastStatementBalance, position, await activity.ActivityAfter(account, position, cancellationToken));
            if (arrival is not Arrival.ReadOn on)
            {
                return arrival;
            }

            position = on.After;
        }
    }

    private static CarryOverFeed FeedOf(FeedToCarryOver row, BusinessDate? accepted, Arrival? arrival)
    {
        var (feed, check, leftBefore) = row;
        var leaving = new LeavingFeed(
            leftBefore,
            feed.StoppedSince is not null,
            feed.LastSequenceNumber,
            check is null ? null : new LatestCheck(check.SequenceNumber, check.StatementBalance, check.BackendBalance, check.BusinessDate));
        var (balance, position, cannot) = arrival switch
        {
            Arrival.GoesOn goes => (goes.Balance, goes.Position, null),
            Arrival.CannotGoOn not => (not.Balance, null, (CarryOverReason?)not.Reason),
            _ => ((Money?)null, (IntakePosition?)null, (CarryOverReason?)null),
        };
        return new CarryOverFeed(
            feed.FeedId, feed.AccountNumber, feed.LastSequenceNumber, feed.LastStatementBalance, balance, position, [.. new[] { leaving.Reason(accepted), cannot }.OfType<CarryOverReason>()]);
    }

    private static CarryOverFeed AsItsRecordHasIt(FeedCarryOverRecord record, string accountNumber) => new(
        record.FeedId, accountNumber, record.AtSequenceNumber, record.StatementBalance, BackendBalance: null, record.PositionGiven is { } given ? IntakePosition.Of(given) : null, []);

    /// <summary>What the store held at one moment.</summary>
    private sealed record Picture(bool InAThird, IReadOnlyList<FeedToCarryOver> Leaving, IReadOnlyList<CarryOverFeed> Already, BusinessDate? Accepted, bool Held);
}
