using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Accruals;

/// <summary>What accruing a business date gave (PE2 R20).</summary>
public abstract record AccrueOutcome
{
    private AccrueOutcome()
    {
    }

    /// <summary>Every account that earns interest has its accrual of the date.</summary>
    /// <param name="Count">The number of the accruals of the date, whichever run made them.</param>
    public sealed record Accrued(long Count) : AccrueOutcome;

    /// <summary>The date is not closing. The page that found it so wrote nothing.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : AccrueOutcome;

    /// <summary>The stop was signalled before every page was done. The pages that are done stay.</summary>
    public sealed record Stopped : AccrueOutcome;

    /// <summary>The store did not grant its locks. The pages that are done stay.</summary>
    public sealed record TryAgainLater : AccrueOutcome;
}

/// <summary>
/// Accruing a business date (PE2 R20, ADR 0009 points 9 to 18): a day's interest for every account that earns interest, by what the account holds at the
/// close of the date. It works in pages. A page is one module transaction, in which the accruals, the interest rows and one posting are written, so at every
/// moment each interest payable GL account holds the sum of the rounded accrued interest of its accounts. Only the accrual step of EOD calls it.
/// </summary>
/// <remarks>It can be run again for the date any number of times, and leaves what one run that was not stopped leaves. It reads no system time.</remarks>
public sealed class Accruing(
    ModuleTransactions transactions,
    ModuleContexts<InterestDbContext> contexts,
    RatesReading rates,
    AccountsWithProductsReading accounts,
    PostingEngine engine,
    IMeterFactory meters,
    ILogger<Accruing> logger)
{
    /// <summary>How many accounts a page has at most.</summary>
    public int AccountsInAPage { get; init; } = 500;

    /// <summary>Makes the accruals of the business date, which is closing.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public Task<AccrueOutcome> Accrue(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{transactions} {contexts} {rates} {accounts} {engine} {meters} {logger}");
}
