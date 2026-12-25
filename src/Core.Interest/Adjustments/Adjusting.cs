using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Adjustments;

/// <summary>What adjusting a business date gave (PE6 R14).</summary>
public abstract record AdjustOutcome
{
    private AdjustOutcome()
    {
    }

    /// <summary>Every account that earns interest and that a back-dated line of the date names has its interest adjustment.</summary>
    /// <param name="Count">The number of the interest adjustments of the date, whichever run made them.</param>
    public sealed record Adjusted(long Count) : AdjustOutcome;

    /// <summary>The date is not closing. The page that found it so wrote nothing.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : AdjustOutcome;

    /// <summary>The stop was signalled before every page was done. The pages that are done stay.</summary>
    public sealed record Stopped : AdjustOutcome;

    /// <summary>The store did not grant its locks. The pages that are done stay.</summary>
    public sealed record TryAgainLater : AdjustOutcome;
}

/// <summary>
/// Adjusting a business date (PE6 R14, ADR 0009 points 31 to 33): what the lines that were booked on the date with an earlier value date change of the interest of
/// the days before it, once, for every account that earns interest. It works in pages. A page is one module transaction, in which the interest adjustments, their
/// days, the interest rows and one posting are written, so at every moment each interest payable GL account holds the sum of the rounded accrued interest of its
/// accounts. It changes no accrual, no interest payment and no posting that is there. Only the adjustment step of EOD calls it, after the accrual step.
/// </summary>
/// <remarks>It can be run again for the date any number of times, and leaves what one run that was not stopped leaves. It reads no system time.</remarks>
public sealed class Adjusting
{
    public Adjusting(
        ModuleTransactions transactions,
        ModuleContexts<InterestDbContext> contexts,
        RatesReading rates,
        AccountsWithProductsReading accounts,
        BackDatedLinesReading backDated,
        ManyAccountSumsReading sums,
        PostingEngine engine,
        IMeterFactory meters,
        ILogger<Adjusting> logger)
    {
    }

    /// <summary>How many accounts a page has at most: from 1 to 100, whose products are read at once.</summary>
    public int AccountsInAPage { get; init; } = 100;

    /// <summary>Makes the interest adjustments of the business date, which is closing.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public Task<AdjustOutcome> Adjust(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken) => throw new NotImplementedException();
}
