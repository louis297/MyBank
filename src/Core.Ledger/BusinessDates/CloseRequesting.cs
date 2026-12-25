using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>What asking for a close gave (CL1 R19).</summary>
public abstract record RequestCloseOutcome
{
    private RequestCloseOutcome()
    {
    }

    /// <summary>The request is recorded. EOD takes it up, in bank-worker.</summary>
    public sealed record Recorded : RequestCloseOutcome;

    /// <summary>There is a request for the date, whoever asked and whatever became of it.</summary>
    public sealed record AlreadyRequested : RequestCloseOutcome;

    /// <summary>The date is before the business date.</summary>
    public sealed record AlreadyClosed : RequestCloseOutcome;

    /// <summary>The date is after the business date, which is given, and the core is on the real calendar.</summary>
    public sealed record NotTheBusinessDate(BusinessDate BusinessDate) : RequestCloseOutcome;

    /// <summary>The core is in fast-forward, and the date is after the latest one that a request may name (PE3 R8). Both are given.</summary>
    public sealed record TooFarAhead(BusinessDate BusinessDate, BusinessDate Latest) : RequestCloseOutcome;

    public sealed record NoBusinessDate : RequestCloseOutcome;

    /// <summary>The store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : RequestCloseOutcome;
}

/// <summary>
/// The use case by which an operator asks for the close of the business date (CL1 R19) or, in fast-forward, of every business date up to a later
/// one (PE3 R8). It records one request, for the date that it names, and closes nothing: EOD carries it out, in bank-worker. It is harmless to
/// repeat by that date.
/// </summary>
public sealed class CloseRequesting(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<CloseRequesting> logger)
{
    public async Task<RequestCloseOutcome> Request(BusinessDate date, string operatorName, CancellationToken cancellationToken)
    {
        UseCaseOutcome<RequestCloseOutcome> run;
        try
        {
            run = await transactions.Run((transaction, token) => Record(transaction, date, operatorName, token), cancellationToken);
        }
        catch (DbUpdateException error) when (ModuleContexts<LedgerDbContext>.LostAKey(error))
        {
            // Another request for the date wrote first, and has committed.
            return new RequestCloseOutcome.AlreadyRequested();
        }

        if (run is not UseCaseOutcome<RequestCloseOutcome>.Done { Value: var outcome })
        {
            return new RequestCloseOutcome.TryAgainLater();
        }

        if (outcome is RequestCloseOutcome.Recorded)
        {
            logger.LogInformation("Recorded the request of {Operator} to close the business date {BusinessDate}.", operatorName, date);
        }

        return outcome;
    }

    /// <summary>
    /// It takes the business date, so the date does not move under it. It goes on when the date is closing or due: a request to
    /// close is not business.
    /// </summary>
    private async Task<RequestCloseOutcome> Record(ModuleTransaction transaction, BusinessDate date, string operatorName, CancellationToken cancellationToken)
    {
        var businessDate = await taking.Take(transaction, cancellationToken) switch
        {
            TakeBusinessDateOutcome.Taken taken => taken.Date,
            TakeBusinessDateOutcome.NotTakingBusiness not => not.Date,
            var other => throw new InvalidOperationException($"Taking the business date gave {other}."),
        };
        if (businessDate is not { } current)
        {
            return new RequestCloseOutcome.NoBusinessDate();
        }

        await using var context = transaction.LedgerContext();
        var mode = await context.FirstBusinessDates.AsNoTracking().Select(row => row.CalendarMode).SingleAsync(cancellationToken);
        switch (AskingForAClose.ReasonNotTo(date, current, mode))
        {
            case NotToAskReason.AlreadyClosed:
                return new RequestCloseOutcome.AlreadyClosed();
            case NotToAskReason.NotTheBusinessDate:
                return new RequestCloseOutcome.NotTheBusinessDate(current);
            case NotToAskReason.TooFarAhead:
                return new RequestCloseOutcome.TooFarAhead(current, AskingForAClose.LatestDate(current));
        }

        if (await context.CloseRequests.AsNoTracking().AnyAsync(row => row.BusinessDate == date, cancellationToken))
        {
            return new RequestCloseOutcome.AlreadyRequested();
        }

        context.CloseRequests.Add(new CloseRequestRecord
        {
            BusinessDate = date,
            RequestedBy = operatorName,
            RequestedAt = time.GetUtcNow(),
            State = CloseRequestState.Requested,
        });
        await context.SaveChangesAsync(cancellationToken);
        return new RequestCloseOutcome.Recorded();
    }
}
