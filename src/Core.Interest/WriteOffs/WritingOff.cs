using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.WriteOffs;

/// <summary>What writing off the accrued interest of an account gave (PE6 R20).</summary>
public abstract record WriteOffOutcome
{
    private WriteOffOutcome()
    {
    }

    /// <summary>What the account had accrued below zero is given up.</summary>
    public sealed record WrittenOff(InterestWriteOff WriteOff) : WriteOffOutcome;

    /// <summary>The account has a write-off that is booked on the business date, whoever asked for it. Nothing was written.</summary>
    public sealed record AlreadyWrittenOff(InterestWriteOff WriteOff) : WriteOffOutcome;

    /// <summary>The account has accrued nothing, or what does not round to an amount below zero. Nothing was written.</summary>
    public sealed record NothingToWriteOff : WriteOffOutcome;

    /// <summary>No account has the number.</summary>
    public sealed record UnknownAccount : WriteOffOutcome;

    /// <summary>The account is closed.</summary>
    public sealed record AccountClosed : WriteOffOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : WriteOffOutcome;
}

/// <summary>
/// The use case that writes accrued interest off (PE6 R20, ADR 0009 point 33): an operator has the bank give up what an account has accrued below zero, before the
/// account is closed, or because it earns too little to earn that back. It is given no amount and no date, and has no request id: it names a state, "what this
/// account has accrued below zero is given up", so it is harmless to repeat. No money of the customer moves, and it takes no lock on the account.
/// </summary>
public sealed class WritingOff
{
    public WritingOff(
        ModuleTransactions transactions,
        BusinessDateTaking taking,
        AccountReading accounts,
        ProductReading products,
        PostingEngine engine,
        TimeProvider time,
        ILogger<WritingOff> logger)
    {
    }

    /// <summary>Writes off what an account has accrued below zero, the whole of it.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="reason">Why.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public Task<WriteOffOutcome> WriteOff(AccountNumber account, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken) => throw new NotImplementedException();
}
