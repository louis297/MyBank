using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>
/// The close of a business date (CL1 R15 to R17): its start and its finish, each in a transaction of its own that holds the
/// business date lock in exclusive mode. Whoever calls it, the rule decides whether the date closes.
/// </summary>
public sealed class BusinessDateClosing(ModuleTransactions transactions, BankCalendar calendar, TimeProvider time, ILogger<BusinessDateClosing> logger)
{
    /// <summary>
    /// Closes the business date: starts the close, and finishes it. A close that stopped between the two is ended by the next one
    /// of the same date. Of two closes at once each finds the work of the other done, and one of them answers already closed.
    /// </summary>
    public async Task<CloseOutcome> Close(BusinessDate date, CancellationToken cancellationToken)
    {
        CloseOutcome outcome = await Start(date, cancellationToken) switch
        {
            StartCloseOutcome.Started or StartCloseOutcome.AlreadyClosing => await Finish(date, cancellationToken) switch
            {
                FinishCloseOutcome.Closed closed => new CloseOutcome.Closed(closed.BusinessDate),
                FinishCloseOutcome.AlreadyClosed => new CloseOutcome.AlreadyClosed(),
                FinishCloseOutcome.TryAgainLater => new CloseOutcome.TryAgainLater(),
                var other => throw new InvalidOperationException($"The close of {date} had started, and its finish gave {other}."),
            },
            StartCloseOutcome.AlreadyClosed => new CloseOutcome.AlreadyClosed(),
            StartCloseOutcome.NotTheBusinessDate not => new CloseOutcome.NotTheBusinessDate(not.BusinessDate),
            StartCloseOutcome.NotDue => new CloseOutcome.NotDue(),
            StartCloseOutcome.NoBusinessDate => new CloseOutcome.NoBusinessDate(),
            _ => new CloseOutcome.TryAgainLater(),
        };
        if (outcome is CloseOutcome.TryAgainLater)
        {
            logger.LogWarning("The business date {BusinessDate} could not be closed now: the store did not grant its locks three times.", date);
        }

        return outcome;
    }

    /// <summary>Starts the close of the business date. From then on the core takes no change from outside EOD.</summary>
    public async Task<StartCloseOutcome> Start(BusinessDate date, CancellationToken cancellationToken)
    {
        var outcome = await UnderTheLock<StartCloseOutcome>(
            async (context, current, token) =>
            {
                switch (current)
                {
                    case null:
                        return new StartCloseOutcome.NoBusinessDate();
                    case var _ when date < current.Date:
                        return new StartCloseOutcome.AlreadyClosed();
                    case var _ when date > current.Date:
                        return new StartCloseOutcome.NotTheBusinessDate(current.Date);
                    case { State: BusinessDateState.Closing }:
                        return new StartCloseOutcome.AlreadyClosing();
                }

                var now = time.GetUtcNow();
                if (current.First.CalendarMode == CalendarMode.RealCalendar && !calendar.IsDue(date, CalendarMode.RealCalendar, now))
                {
                    return new StartCloseOutcome.NotDue();
                }

                Add(context, new HistoryEntry(date, BusinessDateState.Open).Next, now);
                await context.SaveChangesAsync(token);
                return new StartCloseOutcome.Started();
            },
            new StartCloseOutcome.TryAgainLater(),
            cancellationToken);
        if (outcome is StartCloseOutcome.Started)
        {
            logger.LogInformation("The business date {BusinessDate} is closing.", date);
        }

        return outcome;
    }

    /// <summary>Finishes the close of the business date: it is closed, and the calendar day after it is open, both or neither.</summary>
    public async Task<FinishCloseOutcome> Finish(BusinessDate date, CancellationToken cancellationToken)
    {
        var outcome = await UnderTheLock<FinishCloseOutcome>(
            async (context, current, token) =>
            {
                switch (current)
                {
                    case null:
                        return new FinishCloseOutcome.NoBusinessDate();
                    case var _ when date < current.Date:
                        return new FinishCloseOutcome.AlreadyClosed();
                    case var _ when date > current.Date:
                        return new FinishCloseOutcome.NotTheBusinessDate(current.Date);
                    case { State: BusinessDateState.Open }:
                        return new FinishCloseOutcome.NotClosing();
                }

                var now = time.GetUtcNow();
                var closed = new HistoryEntry(date, BusinessDateState.Closing).Next;
                Add(context, closed, now);
                Add(context, closed.Next, now);
                await context.SaveChangesAsync(token);
                return new FinishCloseOutcome.Closed(closed.Next.Date);
            },
            new FinishCloseOutcome.TryAgainLater(),
            cancellationToken);
        if (outcome is FinishCloseOutcome.Closed { BusinessDate: var next })
        {
            logger.LogInformation("The business date {BusinessDate} is closed, and {NextBusinessDate} is open.", date, next);
        }

        return outcome;
    }

    /// <summary>
    /// One transaction under the business date lock in exclusive mode, given the business date as it is then, or null when the core
    /// has none.
    /// </summary>
    private async Task<T> UnderTheLock<T>(Func<LedgerDbContext, CurrentRows?, CancellationToken, Task<T>> change, T tryAgainLater, CancellationToken cancellationToken)
    {
        var run = await transactions.Run(
            async (transaction, token) =>
            {
                await BusinessDateLock.Take(transaction, TransactionLockMode.Exclusive, token);
                await using var context = transaction.LedgerContext();
                return await change(context, await CurrentRows.Read(context, token), token);
            },
            cancellationToken);
        return run is UseCaseOutcome<T>.Done { Value: var outcome } ? outcome : tryAgainLater;
    }

    private static void Add(LedgerDbContext context, HistoryEntry entry, DateTimeOffset at) =>
        context.BusinessDateChanges.Add(new BusinessDateChangeRecord { BusinessDate = entry.Date, State = entry.State, ChangedAt = at });
}
