using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.BusinessDates;

/// <summary>What taking the business date gave (CL1 R13).</summary>
public abstract record TakeBusinessDateOutcome
{
    private TakeBusinessDateOutcome()
    {
    }

    /// <summary>The core takes business.</summary>
    /// <param name="Date">The business date: the only one that the use case books on. It does not change until the use case has ended.</param>
    /// <param name="First">The first business date of the core (CL4 R3): the books have no day before it.</param>
    public sealed record Taken(BusinessDate Date, BusinessDate First) : TakeBusinessDateOutcome;

    /// <summary>
    /// The new core is not taking business. The use case writes nothing, and gives its own caller "try again later".
    /// </summary>
    /// <param name="Reason">Why.</param>
    /// <param name="Date">The business date, when the core has one.</param>
    public sealed record NotTakingBusiness(NotTakingBusinessReason Reason, BusinessDate? Date) : TakeBusinessDateOutcome;
}

/// <summary>
/// Taking the business date (CL1 R13): what every use case of the new core calls before it changes anything, whether it posts or
/// not, and before it takes any other lock. A caller names no date.
/// </summary>
public sealed class BusinessDateTaking(BankCalendar calendar, TimeProvider time)
{
    /// <summary>
    /// Takes the business date lock in shared mode in the use case's transaction, and reads the business date in it. When the lock
    /// is not granted, the use case is run again (R4).
    /// </summary>
    public async Task<TakeBusinessDateOutcome> Take(ModuleTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        await BusinessDateLock.Take(transaction, TransactionLockMode.Shared, cancellationToken);
        await using var context = transaction.LedgerContext();
        var current = await CurrentRows.Read(context, cancellationToken);
        var isDue = current is not null && calendar.IsDue(current.Date, current.First.CalendarMode, time.GetUtcNow());
        return TakingBusiness.ReasonNotTo(current?.State, isDue) is { } reason
            ? new TakeBusinessDateOutcome.NotTakingBusiness(reason, current?.Date)
            : new TakeBusinessDateOutcome.Taken(current!.Date, current.First.BusinessDate);
    }
}
