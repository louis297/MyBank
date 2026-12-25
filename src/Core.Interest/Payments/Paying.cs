using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Payments;

/// <summary>What paying the interest of a business date gave (PE2 R23).</summary>
public abstract record PayOutcome
{
    private PayOutcome()
    {
    }

    /// <summary>Every account to which interest was due on the date is paid.</summary>
    /// <param name="Count">The number of the interest payments on the cycle that are booked on the date, whichever run made them. Zero on a date on which none is due.</param>
    public sealed record Paid(long Count) : PayOutcome;

    /// <summary>The date is not closing. The page that found it so wrote nothing.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : PayOutcome;

    /// <summary>The stop was signalled before every page was done. The pages that are done stay.</summary>
    public sealed record Stopped : PayOutcome;

    /// <summary>The store did not grant its locks. The pages that are done stay.</summary>
    public sealed record TryAgainLater : PayOutcome;
}

/// <summary>
/// Paying the interest of a business date (PE2 R23, ADR 0009 points 19 to 23): on the first day of a month, each account that earns interest is paid what it
/// has accrued up to the close of the day before. It works in pages. A page is one module transaction, in which the postings, the interest payments and the
/// interest rows are written. Only the pay step of EOD calls it, before the accruals of the date are made.
/// </summary>
/// <remarks>It can be run again for the date any number of times: an account that was paid is found paid.</remarks>
public sealed class Paying(
    ModuleTransactions transactions,
    ModuleContexts<InterestDbContext> contexts,
    RatesReading rates,
    AccountsWithProductsReading accounts,
    BankPostings postings,
    TimeProvider time,
    IMeterFactory meters,
    ILogger<Paying> logger)
{
    /// <summary>How many accounts a page has at most.</summary>
    public int AccountsInAPage { get; init; } = 500;

    /// <summary>Makes the interest payments of the business date, which is closing.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public Task<PayOutcome> Pay(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {contexts} {rates} {accounts} {postings} {time} {meters} {logger}");
}
