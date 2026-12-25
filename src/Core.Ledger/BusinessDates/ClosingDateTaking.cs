using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>What taking the closing date gave (PE3 R5).</summary>
public abstract record TakeClosingDateOutcome
{
    private TakeClosingDateOutcome()
    {
    }

    /// <summary>The date is the business date and is closing.</summary>
    /// <param name="Date">The closing date: the only one that the caller books on or writes under. Its close does not finish until the transaction has ended.</param>
    /// <param name="First">The first business date of the core.</param>
    public sealed record Taken(BusinessDate Date, BusinessDate First) : TakeClosingDateOutcome;

    /// <summary>The date is not closing. The caller writes nothing.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : TakeClosingDateOutcome;
}

/// <summary>
/// Taking the closing date (PE3 R5): how EOD, and nobody else, writes on a business date that is closing. Core.Eod calls it for its own writes, and
/// so does an operation of a core project that a step calls for the close of a date. A caller of any other kind takes the business date
/// (<see cref="BusinessDateTaking"/>), which is not taking business then.
/// </summary>
/// <remarks>
/// The date that it is given is no booking date that its caller chose. It is what the run believes that it is closing, and is held against the
/// business date here, so a run that another has overtaken writes nothing on the day after. It reads no clock: whether the date was due was
/// decided when its close started.
/// </remarks>
public static class ClosingDateTaking
{
    /// <summary>
    /// Takes the business date lock in shared mode in the caller's transaction, as its first lock, and reads the business date in it. So the
    /// finish of the close waits until the transaction has ended. When the lock is not granted, the use case is run again (CL1 R4).
    /// </summary>
    public static async Task<TakeClosingDateOutcome> Take(ModuleTransaction transaction, BusinessDate date, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await BusinessDateLock.Take(transaction, TransactionLockMode.Shared, cancellationToken);
        await using var context = transaction.LedgerContext();
        var current = await CurrentRows.Read(context, cancellationToken);
        return ClosingDate.ReasonNotTo(date, current?.Date, current?.State) is { } reason
            ? new TakeClosingDateOutcome.NotClosing(reason)
            : new TakeClosingDateOutcome.Taken(current!.Date, current.First.BusinessDate);
    }
}
