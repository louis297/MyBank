using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;

namespace MyBank.Core.Interest.Payments;

/// <summary>What an interest payment off the cycle gave (PE2 R25).</summary>
public abstract record PayOffCycleOutcome
{
    private PayOffCycleOutcome()
    {
    }

    /// <summary>The account is paid what it had accrued up to the last close.</summary>
    public sealed record Paid(InterestPayment Payment) : PayOffCycleOutcome;

    /// <summary>The account has an interest payment that is booked on the business date, whoever asked for it. Nothing was written.</summary>
    public sealed record AlreadyPaid(InterestPayment Payment) : PayOffCycleOutcome;

    /// <summary>The account has accrued nothing, or what does not round to an amount above zero. Nothing was written.</summary>
    public sealed record NothingToPay : PayOffCycleOutcome;

    /// <summary>No account has the number.</summary>
    public sealed record UnknownAccount : PayOffCycleOutcome;

    /// <summary>The account is closed. What is left of its accrued interest is never paid.</summary>
    public sealed record AccountClosed : PayOffCycleOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : PayOffCycleOutcome;
}

/// <summary>
/// The use case of an interest payment off the cycle (PE2 R25, ADR 0009 point 24): an operator has an account paid what it has accrued, on a day that is
/// not the first of a month, before the account is closed. It is given no amount and no date, and has no request id: it names a state, "what this account has
/// accrued is paid", so it is harmless to repeat.
/// </summary>
public sealed class PayingOffCycle(
    ModuleTransactions transactions,
    BusinessDateTaking taking,
    AccountReading accounts,
    ProductReading products,
    BankPostings postings,
    TimeProvider time,
    IMeterFactory meters,
    ILogger<PayingOffCycle> logger)
{
    /// <summary>Pays an account what it has accrued.</summary>
    /// <param name="account">An account number that the account number rule has read.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public Task<PayOffCycleOutcome> Pay(AccountNumber account, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {taking} {accounts} {products} {postings} {time} {meters} {logger}");
}
