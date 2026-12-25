using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger;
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
public sealed class Accruing
{
    private static readonly AskedBy Eod = AskedBy.Of("eod");

    private readonly ModuleContexts<InterestDbContext> _contexts;
    private readonly EarningPages _pages;
    private readonly PostingEngine _engine;
    private readonly Counter<long> _accruals;
    private readonly ILogger<Accruing> _logger;

    public Accruing(
        ModuleTransactions transactions,
        ModuleContexts<InterestDbContext> contexts,
        RatesReading rates,
        AccountsWithProductsReading accounts,
        PostingEngine engine,
        IMeterFactory meters,
        ILogger<Accruing> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        (_contexts, _pages, _engine, _logger) = (contexts, new EarningPages(transactions, rates, accounts), engine, logger);
        _accruals = meters.Create(LedgerMeter.Name).CreateCounter<long>(InterestMeter.Accruals, description: "Accruals that were written.");
    }

    /// <summary>How many accounts a page has at most.</summary>
    public int AccountsInAPage { get; init; } = EarningPages.UsualSize;

    /// <summary>Makes the accruals of the business date, which is closing.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public async Task<AccrueOutcome> Accrue(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        var pages = await _pages.GoThrough(date, AccountsInAPage, (transaction, earning, token) => Write(transaction, date, earning, token), PageDone, stopAsked, cancellationToken);
        return pages switch
        {
            PagesOutcome.Done => await Accrued(date, cancellationToken),
            PagesOutcome.NotClosing not => new AccrueOutcome.NotClosing(not.Reason),
            PagesOutcome.Stopped => new AccrueOutcome.Stopped(),
            _ => new AccrueOutcome.TryAgainLater(),
        };

        void PageDone(int written)
        {
            _accruals.Add(written);
            _logger.LogDebug("A page of the accruals of the business date {BusinessDate} is done: {Count} were written.", date, written);
        }
    }

    private async Task<AccrueOutcome> Accrued(BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = _contexts.Create();
        var count = await context.Accruals.LongCountAsync(row => row.BusinessDate == date, cancellationToken);
        _logger.LogInformation("The interest of the business date {BusinessDate} is accrued: it has {Count} accruals.", date, count);
        return new AccrueOutcome.Accrued(count);
    }

    /// <summary>The work of a page: the accruals that its accounts do not have yet, their interest rows, and one posting.</summary>
    private async Task<int> Write(ModuleTransaction transaction, BusinessDate date, IReadOnlyList<EarningAccount> earning, CancellationToken cancellationToken)
    {
        await using var context = transaction.InterestContext();
        var ids = earning.Select(its => its.Id.Value).ToList();
        var done = await context.Accruals.AsNoTracking().Where(row => ids.Contains(row.AccountId) && row.BusinessDate == date).Select(row => row.AccountId).ToHashSetAsync(cancellationToken);
        var left = earning.Where(its => !done.Contains(its.Id.Value)).ToList();
        if (left.Count == 0)
        {
            return 0;
        }

        var accruals = left.ConvertAll(its => AccrualOf(its, date));
        context.Accruals.AddRange(accruals);

        // Before the interest rows: of two runs that make one page at once, the key of an accrual refuses the second, which is run again and finds them.
        await context.SaveChangesAsync(cancellationToken);

        var rows = await context.AccruedInterest.Where(row => ids.Contains(row.AccountId)).ToDictionaryAsync(row => row.AccountId, cancellationToken);
        var toBook = left.Zip(accruals, (its, accrual) => new AccrualToBook(its.GlAccounts, Raise(context, rows.GetValueOrDefault(accrual.AccountId), accrual))).ToList();
        await context.SaveChangesAsync(cancellationToken);
        await Book(transaction, date, left[0].Id, PageLines.Of(toBook), cancellationToken);
        return left.Count;
    }

    private static AccrualRecord AccrualOf(EarningAccount its, BusinessDate date) => new()
    {
        AccountId = its.Id.Value,
        BusinessDate = date,
        Currency = its.Account.Currency,
        Amount = DayInterest.Of(its.Account.Kept, its.Interest.Tiers, its.Interest.YearPart),
        Balance = its.Account.Kept,
        RateSetNumber = its.Interest.RateSet.Value,
    };

    /// <summary>Raises the accrued interest of the account by the accrual, which may be its first (R19). It gives the GL amount of the accrual.</summary>
    private static Money Raise(InterestDbContext context, AccruedInterestRecord? row, AccrualRecord accrual)
    {
        var before = row?.Amount ?? UnroundedAmount.Zero(accrual.Currency);
        var after = before + accrual.Amount;
        if (row is null)
        {
            context.AccruedInterest.Add(new AccruedInterestRecord { AccountId = accrual.AccountId, Currency = accrual.Currency, Amount = after, AccruedThrough = accrual.BusinessDate });
        }
        else
        {
            (row.Amount, row.AccruedThrough) = (after, accrual.BusinessDate);
        }

        return AccruedMoney.OfAnAccrual(before, after);
    }

    /// <summary>Makes the posting of the page, unless it has no line.</summary>
    private async Task Book(ModuleTransaction transaction, BusinessDate date, AccountId lowest, IReadOnlyList<PostingLine> lines, CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var asked = new PostingAsked(InterestReferences.OfAPage(date, lowest), PostingKind.Accrual, ValueDate: null, Eod, Narrative: null, lines);
        if (await _engine.PostForTheClose(transaction, asked, date, cancellationToken) is not PostingOutcome.Posted and var other)
        {
            throw new InvalidOperationException($"The accruals of the business date {date} could not be booked under {asked.Reference}: {other}.");
        }
    }
}
