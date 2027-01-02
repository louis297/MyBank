using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Store;
using MyBank.Payments;
using MyBank.Payments.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Intake;

/// <summary>How a run of intake ended.</summary>
public enum RunEnd
{
    /// <summary>The run took its pages in.</summary>
    Done,

    /// <summary>The feed's position was not the one the page was asked after: nothing was written (R35).</summary>
    FeedMoved,

    /// <summary>The feed was stopped: an item could not be taken in (R39), or the backend does not have the account (R40).</summary>
    Stopped,

    /// <summary>Another run held the feed's lock: this one changed nothing (R33).</summary>
    Busy,

    /// <summary>The feed is withdrawn: nothing was written (CH10 R27).</summary>
    Withdrawn,

    /// <summary>The feed is in another backend than the run's: nothing was asked, or nothing was written (CO2 R3).</summary>
    InAnotherBackend,

    /// <summary>The backend gave no answer that can be used now: the feed is behind, not stopped (R40).</summary>
    Unreachable,

    /// <summary>The payments module could not say what it knows of a page's bookings: the feed is behind, not stopped (CH4 R43).</summary>
    PaymentsUnreachable,

    /// <summary>The adapter failed or broke a rule of the port: nothing of that step was taken in (R40).</summary>
    Fault,

    /// <summary>The store did not grant a lock in three runs of a transaction (R9, R40).</summary>
    TryAgainLater,
}

/// <summary>
/// One run of intake over one feed (CH2 R33, R34 and R40). It opens one connection and takes the feed's application lock
/// on it, without waiting. It asks the port for the account's activity after the feed's intake position, and the payments
/// module for what it knows of the page's bookings (CH4 R43), with no transaction open, and takes each page in, in one transaction of its own on that connection, until the last page,
/// whose transaction also makes the backend balance check, and, when it agreed, ends the business dates before the
/// backend's (CH8 R14). A run has no step that undoes anything. Each of its transactions gives a feed that has no backend that of the run, and writes nothing to
/// one that is in another (CO2 R3). At its end, however it
/// ended, it records how the feed stands (CH7 R29), and tells of a stop that it left as it was (CH11 R16).
/// </summary>
public sealed class IntakeRun(
    ModuleContexts<ChannelsDbContext> contexts,
    IBackendActivity backend,
    IKnownBookings bookings,
    TimeProvider time,
    ILogger<IntakeRun> logger,
    FeedAlerts alerts,
    Func<string>? newEntryId = null,
    Func<string>? newStatementId = null)
{
    private readonly Func<string> _newEntryId = newEntryId ?? EntryIds.New;
    private readonly Func<string> _newStatementId = newStatementId ?? EntryIds.New;

    /// <summary>Whether a transaction of this run has told how the feed's stop stands.</summary>
    private bool _hasTold;

    /// <summary>The name of the application lock of a feed's runs (R33).</summary>
    public static string LockName(int feedId) => string.Create(CultureInfo.InvariantCulture, $"MyBank.Channels.Feed.{feedId}");

    /// <summary>
    /// One run over the feed. The business date is what the backend gave before any run of the tick read activity, or null
    /// when it gave none (CH8 R12): a run never asks for one itself, and ends no date without one.
    /// </summary>
    public async Task<RunEnd> Run(int feedId, BusinessDate? businessDate, CancellationToken cancellationToken)
    {
        await using var connection = await contexts.OpenConnection(cancellationToken);
        await using var held = await SessionLock.TryTake(connection, LockName(feedId), cancellationToken);
        if (held is null)
        {
            return RunEnd.Busy;
        }

        var locked = contexts.On(connection);
        _hasTold = false;
        try
        {
            return await RunLocked(locked, feedId, businessDate, cancellationToken);
        }
        finally
        {
            await Report(locked, feedId, cancellationToken);
        }
    }

    /// <summary>
    /// Records the two gauges of the feed from its row, as the run's last transaction left it. When no transaction of the run told
    /// how the feed's stop stands, as when the backend was out of reach, the row does: a stop that this worker has not told of is
    /// told now (CH11 R16). A row that cannot be read now is not reported: that hides no error of the run, and the next run
    /// reports. A withdrawn feed is not reported either, and neither is one that is in another backend (CO2 R4).
    /// </summary>
    private async Task Report(ModuleContexts<ChannelsDbContext> held, int feedId, CancellationToken cancellationToken)
    {
        try
        {
            await using var context = held.Create();
            if (await context.LiveFeeds.AsNoTracking().SingleOrDefaultAsync(row => row.FeedId == feedId, cancellationToken) is { } feed && !IsInAnother(feed))
            {
                var account = AccountNumber.Of(feed.AccountNumber);
                if (!_hasTold)
                {
                    var item = feed.StopItemBackend is { } name && feed.StopItemId is { } id ? SourceReference.Of(name, id) : null;
                    alerts.Raise(feedId, account, new StopChange(feed.StopReason, feed.StopReason, item));
                }

                alerts.Record(feedId, account, feed.StoppedSince is not null, feed.LastAgreedCheckAt, time.GetUtcNow());
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "How the feed {FeedId} stands could not be read at the end of a run. The next run reports it.", feedId);
        }
    }

    private async Task<RunEnd> RunLocked(ModuleContexts<ChannelsDbContext> held, int feedId, BusinessDate? businessDate, CancellationToken cancellationToken)
    {
        FeedRecord feed;
        await using (var context = held.Create())
        {
            feed = await context.Feeds.AsNoTracking().SingleAsync(row => row.FeedId == feedId, cancellationToken);
        }

        if (IsInAnother(feed))
        {
            return RunEnd.InAnotherBackend;
        }

        var account = AccountNumber.Of(feed.AccountNumber);
        var position = feed.IntakePosition is null ? null : IntakePosition.Of(feed.IntakePosition);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ActivityAnswer answer;
            try
            {
                answer = await backend.ActivityAfter(account, position, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception error)
            {
                logger.LogError(error, "The backend {Backend} failed while asked for the activity of {Account}.", backend.Name, account.Text);
                return RunEnd.Fault;
            }

            cancellationToken.ThrowIfCancellationRequested();
            switch (answer)
            {
                case ActivityAnswer.Unreachable unreachable:
                    logger.LogWarning(
                        "The backend {Backend} could not be reached for the activity of {Account}: {Reason}. The feed is behind, not stopped.",
                        backend.Name, account.Text, unreachable.Reason);
                    return RunEnd.Unreachable;

                case ActivityAnswer.UnknownAccount:
                    return Ended(await held.Run((context, token) => StopUnknown(context, feedId, position, token), cancellationToken), feedId, account);

                case ActivityAnswer.Found found:
                    if (Broken(found.Page, position) is { } problem)
                    {
                        logger.LogError("The backend {Backend} gave a page for {Account} that breaks the port: {Problem}.", backend.Name, account.Text, problem);
                        return RunEnd.Fault;
                    }

                    IReadOnlyDictionary<BookingReference, KnownBooking> known;
                    try
                    {
                        known = await KnownOf(found.Page, cancellationToken);
                    }
                    catch (Exception error) when (!cancellationToken.IsCancellationRequested)
                    {
                        logger.LogWarning(
                            error, "The payments module could not say what it knows of the bookings on {Account}. The feed is behind, not stopped.", account.Text);
                        return RunEnd.PaymentsUnreachable;
                    }

                    var end = Ended(await held.Run((context, token) => TakeIn(context, feedId, position, found.Page, known, businessDate, token), cancellationToken), feedId, account);
                    if (end != RunEnd.Done || found.Page.IsLast)
                    {
                        return end;
                    }

                    position = found.Page.Position;
                    break;

                default:
                    throw new InvalidOperationException($"The port gave an answer of the kind {answer.GetType().Name}.");
            }
        }
    }

    /// <summary>
    /// What the payments module knows of the booking references that the page's movements carry (CH4 R43), asked in one
    /// call. A page that carries none asks nothing.
    /// </summary>
    private async Task<IReadOnlyDictionary<BookingReference, KnownBooking>> KnownOf(ActivityPage page, CancellationToken cancellationToken)
    {
        var references = ReferencesOf(page);
        if (references.Count == 0)
        {
            return PageBookings.None.Known;
        }

        var known = await bookings.Of(references, cancellationToken);
        return references.Zip(known).Where(pair => pair.Second is not null).ToDictionary(pair => pair.First, pair => pair.Second!);
    }

    private static List<BookingReference> ReferencesOf(ActivityPage page) =>
        [.. page.Items.OfType<Movement>().Select(movement => movement.BookingReference).OfType<BookingReference>().Distinct()];

    /// <summary>
    /// The end of a transaction of the run, after it committed, with the alert of what it did to the feed's stop; or
    /// "try again later" when R9 gave up on it.
    /// </summary>
    private RunEnd Ended(UseCaseOutcome<Step> outcome, int feedId, AccountNumber account)
    {
        if (outcome is UseCaseOutcome<Step>.Done done)
        {
            if (done.Value.EndedDays is [var first, ..] days)
            {
                logger.LogInformation(
                    "The business dates from {FirstDate} to {LastDate} have ended for {Account}: {Count} statement days.",
                    first.Date, days[^1].Date, account.Text, days.Count);
            }

            if (done.Value.Change is { } change)
            {
                alerts.Raise(feedId, account, change);
                _hasTold = true;
            }

            return done.Value.End;
        }

        logger.LogWarning("A transaction of intake for {Account} was not granted its locks three times. The next tick tries again.", account.Text);
        return RunEnd.TryAgainLater;
    }

    /// <summary>What makes a page break R18 or R19, or null when it keeps them.</summary>
    private string? Broken(ActivityPage page, IntakePosition? askedAfter)
    {
        if (!page.IsLast && page.Position is not null && page.Position.Equals(askedAfter))
        {
            return $"a page that is not the last has the position it was asked after, {askedAfter}";
        }

        if (page.Position is null && askedAfter is not null)
        {
            return $"a page has no position, and was asked after {askedAfter}";
        }

        return page.Items.Select(item => item.Source).OfType<SourceReference>().FirstOrDefault(source => source.Backend != backend.Name) is { } foreign
            ? $"the item {foreign} names another backend than {backend.Name}"
            : null;
    }

    /// <summary>Stops the feed of an account the backend does not have (R40), when the feed is live and has not moved.</summary>
    private async Task<Step> StopUnknown(ChannelsDbContext context, int feedId, IntakePosition? askedAfter, CancellationToken cancellationToken)
    {
        var feed = await LockedFeed(context, feedId, cancellationToken);
        if (await Passed(context, feed, askedAfter, cancellationToken) is { } end)
        {
            return new Step(end);
        }

        feed.Backend = backend.Name;
        var change = Stop(feed, Reasons.UnknownAccount, item: null, time.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
        return new Step(RunEnd.Stopped, change);
    }

    private static Task<FeedRecord> LockedFeed(ChannelsDbContext context, int feedId, CancellationToken cancellationToken) =>
        context.Feeds.FromSql($"SELECT * FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = {feedId}").SingleAsync(cancellationToken);

    /// <summary>
    /// How the run ends when the answer it brings is of no use to the feed any more, read under the lock of the feed's row: the
    /// feed is withdrawn (CH10 R27), it goes on in another backend (CO2 R3), or it has moved. Null when the feed is as it was when
    /// the backend was asked.
    /// </summary>
    private async Task<RunEnd?> Passed(ChannelsDbContext context, FeedRecord feed, IntakePosition? askedAfter, CancellationToken cancellationToken)
    {
        if (await context.IsWithdrawn(feed, cancellationToken))
        {
            return RunEnd.Withdrawn;
        }

        if (IsInAnother(feed))
        {
            return RunEnd.InAnotherBackend;
        }

        return string.Equals(feed.IntakePosition, askedAfter?.Text, StringComparison.Ordinal) ? null : RunEnd.FeedMoved;
    }

    /// <summary>Whether the feed is in another backend than the one that this run asks (CO2 R2). A feed with no backend is in none.</summary>
    private bool IsInAnother(FeedRecord feed) => feed.Backend is { } name && !string.Equals(name, backend.Name, StringComparison.Ordinal);

    /// <summary>The transaction of one page (R35).</summary>
    private async Task<Step> TakeIn(
        ChannelsDbContext context, int feedId, IntakePosition? askedAfter, ActivityPage page, IReadOnlyDictionary<BookingReference, KnownBooking> known,
        BusinessDate? businessDate, CancellationToken cancellationToken)
    {
        var feed = await LockedFeed(context, feedId, cancellationToken);
        if (await Passed(context, feed, askedAfter, cancellationToken) is { } end)
        {
            return new Step(end);
        }

        feed.Backend = backend.Name;
        var ids = page.Items.Select(_ => _newEntryId()).ToList();
        var now = time.GetUtcNow();
        var result = PageIntake.TakeIn(
            new FeedState(AccountNumber.Of(feed.AccountNumber), feed.Currency, feed.LastSequenceNumber, feed.LastStatementBalance),
            page.Items,
            await Known(context, feed, page.Items, cancellationToken),
            new PageBookings(known, await OnAnEntry(context, feedId, page, cancellationToken), await Returned(context, feedId, known, cancellationToken)),
            ids,
            now);
        if (result is PageIntakeResult.CannotTakeIn refused)
        {
            var stopped = Stop(feed, refused.Reason, refused.Source, now) with { Text = refused.Text };
            await context.SaveChangesAsync(cancellationToken);
            return new Step(RunEnd.Stopped, stopped);
        }

        var taken = (PageIntakeResult.Taken)result;
        foreach (var entry in taken.Entries)
        {
            context.StatementEntries.Add(Record(feedId, feed, entry));
        }

        feed.IntakePosition = page.Position?.Text ?? feed.IntakePosition;
        feed.LastSequenceNumber = taken.LastSequenceNumber;
        feed.LastStatementBalance = taken.LastBalance;
        var change = page.IsLast ? Check(context, feed, page.Balance!, businessDate, now) : null;
        await context.SaveChangesAsync(cancellationToken);

        // Only a check that agreed leaves no stop. Most runs find that no date is due, and read nothing more.
        return change is { After: null } && businessDate is { } open && (feed.NextStatementDate is not { } next || next < open)
            ? new Step(RunEnd.Done, change, await EndDates(context, feed, open, now, cancellationToken))
            : new Step(RunEnd.Done, change);
    }

    /// <summary>
    /// Ends the feed's business dates before the backend's, in the transaction of a check that agreed (CH8 R14): writes a
    /// statement day for each, and moves the next statement date on. The page's entries are in the store by now, and the
    /// lock on the feed's row lets no other be appended. Gives back the days.
    /// </summary>
    private async Task<IReadOnlyList<StatementDay>> EndDates(
        ChannelsDbContext context, FeedRecord feed, BusinessDate businessDate, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var last = await context.StatementDays.AsNoTracking()
            .Where(day => day.FeedId == feed.FeedId)
            .OrderByDescending(day => day.StatementDate)
            .FirstOrDefaultAsync(cancellationToken);
        var lastCut = last is null ? FeedCut.Start(feed.Currency) : new FeedCut(last.LastSequenceNumber, last.ClosingBalance);
        var after = await context.StatementEntries.AsNoTracking()
            .Where(entry => entry.FeedId == feed.FeedId && entry.SequenceNumber > lastCut.SequenceNumber)
            .OrderBy(entry => entry.SequenceNumber)
            .Select(entry => new { entry.SequenceNumber, entry.BookingDate, Balance = EF.Property<decimal>(entry, "_statementBalance") })
            .ToListAsync(cancellationToken);

        var ended = StatementDates.End(
            feed.NextStatementDate,
            businessDate,
            lastCut,
            after.ConvertAll(entry => new DatedEntry(entry.SequenceNumber, entry.BookingDate, Money.Of(entry.Balance, feed.Currency))),
            _newStatementId,
            now);
        context.StatementDays.AddRange(ended.Days.Select(day => Record(feed, day)));
        feed.NextStatementDate = ended.NextStatementDate;
        await context.SaveChangesAsync(cancellationToken);
        return ended.Days;
    }

    /// <summary>
    /// The backend balance check, in the transaction of the last page (R42 to R45). A check that agrees moves the serving
    /// limit, writes its time on the feed (CH3 R26) and starts the feed again. One that differs stops it. A balance in another currency is no comparison.
    /// The row of either keeps the business date that the run was given (CH8 R13).
    /// </summary>
    private static StopChange Check(ChannelsDbContext context, FeedRecord feed, Money backendBalance, BusinessDate? businessDate, DateTimeOffset now)
    {
        var result = BalanceCheck.Compare(feed.LastStatementBalance, backendBalance);
        if (result == CheckResult.OtherCurrency)
        {
            return Stop(feed, Reasons.BalanceCurrency, item: null, now) with { FeedBalance = feed.LastStatementBalance, BackendBalance = backendBalance };
        }

        context.BackendBalanceChecks.Add(new BackendBalanceCheckRecord
        {
            FeedId = feed.FeedId,
            SequenceNumber = feed.LastSequenceNumber,
            Currency = feed.Currency,
            StatementBalance = feed.LastStatementBalance,
            BackendBalance = backendBalance,
            CheckedAt = now,
            BusinessDate = businessDate,
        });

        if (result == CheckResult.Agreed)
        {
            var before = feed.StopReason;
            feed.ServingLimit = feed.LastSequenceNumber;
            feed.LastAgreedCheckAt = now;
            feed.StoppedSince = null;
            feed.StopReason = null;
            feed.StopItemBackend = null;
            feed.StopItemId = null;
            return new StopChange(before, After: null);
        }

        return Stop(feed, Reasons.BalanceDiffers, item: null, now) with { FeedBalance = feed.LastStatementBalance, BackendBalance = backendBalance };
    }

    /// <summary>
    /// Marks the feed stopped (R44): since the instant it first stopped, with the reason found now, and the item's
    /// source reference when an item was the reason.
    /// </summary>
    private static StopChange Stop(FeedRecord feed, string reason, SourceReference? item, DateTimeOffset now)
    {
        var before = feed.StopReason;
        feed.StoppedSince ??= now;
        feed.StopReason = reason;
        feed.StopItemBackend = item?.Backend;
        feed.StopItemId = item?.Id;
        return new StopChange(before, reason, item);
    }

    /// <summary>What one transaction of the run gives back: how it ended, what it did to the feed's stop, and the business dates it ended.</summary>
    private sealed record Step(RunEnd End, StopChange? Change = null, IReadOnlyList<StatementDay>? EndedDays = null);

    /// <summary>
    /// For every source reference the page names, the entry of the feed that carries it: with, for an entry made from
    /// an undoing, the source reference of the movement it undid, and for an entry made from a movement, whether an entry
    /// made from an undoing returns it. The entry of a payment that came back returns its debit, and undoes nothing (CH5 R31).
    /// </summary>
    private static async Task<IReadOnlyDictionary<SourceReference, KnownEntry>> Known(
        ChannelsDbContext context, FeedRecord feed, IReadOnlyList<ActivityItem> items, CancellationToken cancellationToken)
    {
        var named = items.Select(item => item.Source)
            .Concat(items.OfType<Undoing>().Select(undoing => undoing.Undoes))
            .OfType<SourceReference>()
            .ToHashSet();
        var ids = named.Select(source => source.Id).Distinct().ToList();
        var found = (await context.StatementEntries.AsNoTracking()
                .Where(entry => entry.FeedId == feed.FeedId && ids.Contains(entry.SourceId))
                .ToListAsync(cancellationToken))
            .Where(entry => named.Contains(SourceReference.Of(entry.SourceBackend, entry.SourceId)))
            .ToList();

        var undoing = StoreWords.Of(EntryOrigin.Undoing);
        var entryIds = found.Select(entry => entry.EntryId).ToList();
        var undone = (await context.StatementEntries.AsNoTracking()
                .Where(entry => entry.FeedId == feed.FeedId && entry.MadeFrom == undoing && entry.ReturnOf != null && entryIds.Contains(entry.ReturnOf))
                .Select(entry => entry.ReturnOf!)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        var returned = found.Where(entry => entry.MadeFrom == undoing).Select(entry => entry.ReturnOf).OfType<string>().ToList();
        var sourceOfReturned = (await context.StatementEntries.AsNoTracking()
                .Where(entry => entry.FeedId == feed.FeedId && returned.Contains(entry.EntryId))
                .Select(entry => new { entry.EntryId, entry.SourceBackend, entry.SourceId })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.EntryId, entry => SourceReference.Of(entry.SourceBackend, entry.SourceId), StringComparer.Ordinal);

        return found.ToDictionary(
            entry => SourceReference.Of(entry.SourceBackend, entry.SourceId),
            entry => new KnownEntry(
                SourceReference.Of(entry.SourceBackend, entry.SourceId),
                entry.EntryId,
                StoreWords.OriginOf(entry.MadeFrom),
                StoreWords.DirectionOf(entry.Direction),
                entry.Amount,
                entry.BookingDate,
                entry.ValueDate,
                StoreWords.KindOf(entry.Kind),
                entry.BookingReference is null ? null : BookingReference.Of(entry.BookingReference),
                entry.ReturnOf is null ? null : sourceOfReturned.GetValueOrDefault(entry.ReturnOf),
                undone.Contains(entry.EntryId)));
    }

    /// <summary>
    /// Those of the page's booking references that an entry of this feed carries already (CH4 R45). The entries of a withdrawn feed
    /// of the account carry some of the same ones (CH10 R26).
    /// </summary>
    private static async Task<IReadOnlySet<BookingReference>> OnAnEntry(ChannelsDbContext context, int feedId, ActivityPage page, CancellationToken cancellationToken)
    {
        var references = ReferencesOf(page).ConvertAll(reference => reference.Text);
        if (references.Count == 0)
        {
            return PageBookings.None.OnAnEntry;
        }

        // The last condition names the filter of the index, which SQL Server then knows it can use.
        var found = await context.StatementEntries.AsNoTracking()
            .Where(entry => entry.FeedId == feedId && references.Contains(entry.BookingReference!) && entry.BookingReference != null)
            .Select(entry => entry.BookingReference!)
            .ToListAsync(cancellationToken);
        return found.Select(BookingReference.Of).ToHashSet();
    }

    /// <summary>For each booking that a booking of the page returns, the entry of this feed that carries it (CH5 R29).</summary>
    private static async Task<IReadOnlyDictionary<BookingReference, ReturnedEntry>> Returned(
        ChannelsDbContext context, int feedId, IReadOnlyDictionary<BookingReference, KnownBooking> known, CancellationToken cancellationToken)
    {
        var references = known.Values.Select(booking => booking.Returns?.Text).OfType<string>().Distinct().ToList();
        if (references.Count == 0)
        {
            return PageBookings.None.Returned;
        }

        // The last condition names the filter of the index, as above.
        var found = await context.StatementEntries.AsNoTracking()
            .Where(entry => entry.FeedId == feedId && references.Contains(entry.BookingReference!) && entry.BookingReference != null)
            .Select(entry => new { entry.BookingReference, entry.EntryId, entry.Direction })
            .ToListAsync(cancellationToken);
        return found.ToDictionary(entry => BookingReference.Of(entry.BookingReference!), entry => new ReturnedEntry(entry.EntryId, StoreWords.DirectionOf(entry.Direction)));
    }

    private static StatementDayRecord Record(FeedRecord feed, StatementDay day) => new()
    {
        FeedId = feed.FeedId,
        StatementDate = day.Date,
        StatementId = day.StatementId,
        AfterSequenceNumber = day.AfterSequenceNumber,
        LastSequenceNumber = day.LastSequenceNumber,
        Currency = feed.Currency,
        OpeningBalance = day.OpeningBalance,
        ClosingBalance = day.ClosingBalance,
        EndedAt = day.EndedAt,
    };

    private static StatementEntryRecord Record(int feedId, FeedRecord feed, NewEntry entry) => new()
    {
        FeedId = feedId,
        SequenceNumber = entry.SequenceNumber,
        EntryId = entry.EntryId,
        MadeFrom = StoreWords.Of(entry.MadeFrom),
        Direction = StoreWords.Of(entry.Direction),
        Currency = feed.Currency,
        Amount = entry.Amount,
        StatementBalance = entry.StatementBalance,
        BookingDate = entry.BookingDate,
        ValueDate = entry.ValueDate,
        Kind = StoreWords.Of(entry.Kind),
        SourceBackend = entry.Source.Backend,
        SourceId = entry.Source.Id,
        ReturnOf = entry.ReturnOf,
        AppendedAt = entry.AppendedAt,
        BookingReference = entry.Payment?.BookingReference.Text,
        EndToEndId = entry.Payment?.EndToEndId,
        CounterpartyName = entry.Payment?.Counterparty.Name,
        CounterpartyAccount = entry.Payment?.Counterparty.Account,
        Reference = entry.Payment?.Reference,
        ReturnReason = entry.ReturnReason?.Code,
    };
}
