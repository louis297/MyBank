using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Payments.Waiting;
using MyBank.Platform;

namespace MyBank.Channels.CarryingOver;

/// <summary>What a carry-over answered (CO2 R11 and R12).</summary>
public abstract record CarryOverOutcome
{
    private CarryOverOutcome()
    {
    }

    /// <summary>Every feed of the carry-over goes on in the other backend, by this request.</summary>
    public sealed record CarriedOver(CarryOver Done) : CarryOverOutcome;

    /// <summary>No live feed is in the backend that the feeds leave, and these were carried over from it to the other before, each as its record has it.</summary>
    public sealed record AlreadyCarriedOver(IReadOnlyList<CarryOverFeed> Feeds) : CarryOverOutcome;

    /// <summary>No live feed is in the backend that the feeds leave, and none was carried over.</summary>
    public sealed record NothingToCarryOver : CarryOverOutcome;

    /// <summary>Something stands in the way, and each thing is named. Nothing was written.</summary>
    public sealed record Refused(CarryOver Found) : CarryOverOutcome;

    /// <summary>The backend that the feeds go on in is not the host's. Nothing was read.</summary>
    public sealed record NotThisBackend : CarryOverOutcome;

    /// <summary>A live feed is in a backend that is neither of the two.</summary>
    public sealed record ThirdBackend : CarryOverOutcome;

    /// <summary>The texts are no names of two backends. Nothing was read.</summary>
    public sealed record NotTwoBackends : CarryOverOutcome;

    /// <summary>The store did not grant a lock in three runs (CH2 R9). Nothing was written.</summary>
    public sealed record TryAgainLater : CarryOverOutcome;
}

/// <summary>
/// The use case that carries the feeds of the bank over to the host's backend (CO2 R7 to R12), all of them or none. It reads and asks with no transaction open,
/// and writes in one: a record for each feed, and to the feed's row the new backend and the position that it is given there.
/// </summary>
public sealed class FeedsCarryingOver(
    ModuleContexts<ChannelsDbContext> contexts, WaitingWorkReading waiting, IntakeBackend? backend, TimeProvider time, ILogger<FeedsCarryingOver> logger)
{
    private readonly CarryOverGathering _gathering = new(contexts, waiting, backend);

    /// <param name="from">The name of the backend that the feeds leave.</param>
    /// <param name="to">The name of the backend that they go on in, which is the host's.</param>
    /// <param name="operatorName">Who asks for it.</param>
    /// <param name="cancellationToken">Cuts the carry-over off. What is not committed by then is not done.</param>
    public async Task<CarryOverOutcome> CarryOver(string from, string to, string operatorName, CancellationToken cancellationToken)
    {
        if (!CarryOverChecking.AreTwoBackends(from, to))
        {
            return new CarryOverOutcome.NotTwoBackends();
        }

        if (!string.Equals(backend?.Activity.Name, to, StringComparison.Ordinal))
        {
            return new CarryOverOutcome.NotThisBackend();
        }

        switch (await _gathering.Gather(from, to, cancellationToken))
        {
            case Gathered.ThirdBackend:
                return new CarryOverOutcome.ThirdBackend();

            case Gathered.Nothing:
                return new CarryOverOutcome.NothingToCarryOver();

            case Gathered.Already already:
                return new CarryOverOutcome.AlreadyCarriedOver(already.Feeds);

            case Gathered.Found { CarryOver.IsReady: false } found:
                return Refused(found.CarryOver, from, to, operatorName);

            case Gathered.Found found:
                return await contexts.Run((context, token) => TryWrite(context, found, from, to, operatorName, token), cancellationToken) switch
                {
                    UseCaseOutcome<bool>.Done { Value: true } => Done(found.CarryOver, from, to, operatorName),
                    UseCaseOutcome<bool>.Done => Refused(found.CarryOver with { Reasons = [CarryOverReason.MovedMeanwhile] }, from, to, operatorName),
                    _ => new CarryOverOutcome.TryAgainLater(),
                };

            case var other:
                throw new InvalidOperationException($"The gathering gave an answer of the kind {other.GetType().Name}.");
        }
    }

    /// <summary>
    /// The transaction of a carry-over (R11, step 5): takes the lock of each feed's row, in the order of their numbers, and writes only when the bank and every feed
    /// still are what they were when they were read. Gives back whether it has written.
    /// </summary>
    private async Task<bool> TryWrite(ChannelsDbContext context, Gathered.Found found, string from, string to, string operatorName, CancellationToken cancellationToken)
    {
        var feeds = new List<FeedRecord>();
        foreach (var row in found.Rows)
        {
            feeds.Add(await context.LockedFeed(row.Feed.FeedId, cancellationToken));
        }

        // Each of these reads is a statement of its own after the locks: it sees what was written while this transaction waited for them.
        foreach (var (feed, row) in feeds.Zip(found.Rows))
        {
            if (!await IsAsItWas(context, feed, row, cancellationToken))
            {
                return false;
            }
        }

        var accepted = found.CarryOver.Accepted!.Value;
        if (await context.LiveFeeds.CountAsync(feed => feed.Backend == from, cancellationToken) != feeds.Count
            || await context.OpenJump(cancellationToken) is not null
            || await context.AcceptedBusinessDates.AnyAsync(row => row.BusinessDate > accepted, cancellationToken))
        {
            return false;
        }

        var now = time.GetUtcNow();
        foreach (var (feed, carried) in feeds.Zip(found.CarryOver.Feeds))
        {
            context.FeedCarryOvers.Add(new FeedCarryOverRecord
            {
                FeedId = feed.FeedId,
                FromBackend = from,
                ToBackend = to,
                AtSequenceNumber = feed.LastSequenceNumber,
                Currency = feed.Currency,
                StatementBalance = feed.LastStatementBalance,
                PositionLeft = feed.IntakePosition,
                PositionGiven = carried.PositionGiven?.Text,
                BusinessDate = accepted,
                CarriedOverAt = now,
                CarriedOverBy = operatorName,
            });
            feed.Backend = to;
            feed.IntakePosition = carried.PositionGiven?.Text;
        }

        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>Whether a feed, whose row is locked, is what it was when it was read.</summary>
    private static async Task<bool> IsAsItWas(ChannelsDbContext context, FeedRecord feed, FeedToCarryOver row, CancellationToken cancellationToken) =>
        string.Equals(feed.Backend, row.Feed.Backend, StringComparison.Ordinal)
        && feed.StoppedSince is null
        && feed.LastSequenceNumber == row.Feed.LastSequenceNumber
        && string.Equals(feed.IntakePosition, row.Feed.IntakePosition, StringComparison.Ordinal)
        && await context.BackendBalanceChecks.Where(check => check.FeedId == feed.FeedId).MaxAsync(check => (long?)check.CheckId, cancellationToken) == row.Check?.CheckId
        && !await context.IsWithdrawn(feed, cancellationToken);

    private CarryOverOutcome.CarriedOver Done(CarryOver done, string from, string to, string operatorName)
    {
        logger.LogInformation(
            "Carried {Feeds} feeds over from {From} to {To}, at the business date {BusinessDate}, as {Operator} asked.", done.Feeds.Count, from, to, done.Accepted, operatorName);
        return new CarryOverOutcome.CarriedOver(done);
    }

    private CarryOverOutcome.Refused Refused(CarryOver found, string from, string to, string operatorName)
    {
        logger.LogWarning(
            "No feed was carried over from {From} to {To}, as {Operator} asked. In the way of the bank: {BankReasons}. In the way of feeds: {FeedReasons}.",
            from, to, operatorName, Words(found.Reasons), Words(found.Feeds.SelectMany(feed => feed.Reasons)));
        return new CarryOverOutcome.Refused(found);
    }

    /// <summary>The words of the reasons, each once, or that there is none.</summary>
    private static string Words(IEnumerable<CarryOverReason> reasons) => string.Join(", ", reasons.Distinct().Select(reason => reason.Word()).DefaultIfEmpty("nothing"));
}
