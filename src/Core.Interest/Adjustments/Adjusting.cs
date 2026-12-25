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
    /// <summary>How many accounts a page has at most, unless a test says otherwise.</summary>
    private const int UsualSize = 100;

    private readonly ModuleTransactions _transactions;
    private readonly ModuleContexts<InterestDbContext> _contexts;
    private readonly RatesReading _rates;
    private readonly AccountsWithProductsReading _accounts;
    private readonly BackDatedLinesReading _backDated;
    private readonly ManyAccountSumsReading _sums;
    private readonly PostingEngine _engine;
    private readonly Counter<long> _adjustments;
    private readonly ILogger<Adjusting> _logger;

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
        ArgumentNullException.ThrowIfNull(meters);
        (_transactions, _contexts, _rates, _accounts, _backDated, _sums, _engine, _logger) = (transactions, contexts, rates, accounts, backDated, sums, engine, logger);
        _adjustments = meters.Create(LedgerMeter.Name).CreateCounter<long>(InterestMeter.Adjustments, description: "Interest adjustments that were written.");
    }

    /// <summary>How many accounts a page has at most: from 1 to 100, whose products are read at once.</summary>
    public int AccountsInAPage { get; init; } = UsualSize;

    /// <summary>Makes the interest adjustments of the business date, which is closing.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public async Task<AdjustOutcome> Adjust(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        var earning = await EarningProducts.On(_rates, date, cancellationToken);
        var pages = await _transactions.GoThrough(date, (transaction, after, token) => Page(transaction, date, earning, after, token), PageDone, stopAsked, cancellationToken);
        return pages switch
        {
            PagesOutcome.Done => await Adjusted(date, cancellationToken),
            PagesOutcome.NotClosing not => new AdjustOutcome.NotClosing(not.Reason),
            PagesOutcome.Stopped => new AdjustOutcome.Stopped(),
            _ => new AdjustOutcome.TryAgainLater(),
        };

        void PageDone(int written)
        {
            _adjustments.Add(written);
            _logger.LogDebug("A page of the interest adjustments of the business date {BusinessDate} is done: {Count} were written.", date, written);
        }
    }

    private async Task<AdjustOutcome> Adjusted(BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = _contexts.Create();
        var count = await context.InterestAdjustments.LongCountAsync(row => row.BusinessDate == date, cancellationToken);
        _logger.LogInformation("The interest adjustments of the business date {BusinessDate} are done: it has {Count}.", date, count);
        return new AdjustOutcome.Adjusted(count);
    }

    /// <summary>The next accounts that a back-dated line of the date names, and the work on those of them that earn interest.</summary>
    private async Task<PageDone> Page(ModuleTransaction transaction, BusinessDate date, EarningProducts earning, AccountId? after, CancellationToken cancellationToken)
    {
        var lines = await _backDated.Read(transaction, date, after, AccountsInAPage, cancellationToken);
        if (lines.Count == 0)
        {
            return new PageDone(0, null);
        }

        var linesOf = lines.ToDictionary(its => its.Account);
        var read = await _accounts.Read(transaction, linesOf.Keys, cancellationToken);
        var written = await Write(transaction, date, [.. earning.Among(read).Select(its => new LateAccount(its, linesOf[its.Id]))], cancellationToken);
        return new PageDone(written, lines.Count < AccountsInAPage ? null : lines[^1].Account);
    }

    /// <summary>The interest adjustments that the accounts do not have yet, with their days, the interest rows, and one posting.</summary>
    private async Task<int> Write(ModuleTransaction transaction, BusinessDate date, IReadOnlyList<LateAccount> late, CancellationToken cancellationToken)
    {
        await using var context = transaction.InterestContext();
        var ids = late.Select(its => its.Id.Value).ToList();
        var done = await context.InterestAdjustments.AsNoTracking()
            .Where(row => ids.Contains(row.AccountId) && row.BusinessDate == date).Select(row => row.AccountId).ToHashSetAsync(cancellationToken);
        var left = late.Where(its => !done.Contains(its.Id.Value)).ToList();
        if (left.Count == 0)
        {
            return 0;
        }

        var days = await DaysOf(transaction, context, date, left, cancellationToken);
        var adjustments = left.ConvertAll(its => AdjustmentOf(its, date, days[its.Id]));
        context.InterestAdjustments.AddRange(adjustments);

        // Before their days and the interest rows: of two runs that make one page at once, the key of an interest adjustment refuses the second, which is run
        // again and finds them.
        await context.SaveChangesAsync(cancellationToken);
        context.InterestAdjustmentDays.AddRange(days.Values.SelectMany(its => its));
        await context.SaveChangesAsync(cancellationToken);

        var rows = await context.AccruedInterest.Where(row => ids.Contains(row.AccountId)).ToDictionaryAsync(row => row.AccountId, cancellationToken);
        var toBook = left.Zip(adjustments, (its, adjustment) => new AccrualToBook(its.Account.GlAccounts, Move(rows.GetValueOrDefault(adjustment.AccountId), adjustment))).ToList();
        await context.SaveChangesAsync(cancellationToken);
        await _engine.Book(transaction, date, InterestReferences.OfAPageOfAdjustments(date, left[0].Id), PageLines.Of(toBook), cancellationToken);
        return left.Count;
    }

    /// <summary>For each of the accounts, a day for each accrual from its first value date to the day before the business date.</summary>
    private async Task<Dictionary<AccountId, List<InterestAdjustmentDayRecord>>> DaysOf(
        ModuleTransaction transaction, InterestDbContext context, BusinessDate date, List<LateAccount> late, CancellationToken cancellationToken)
    {
        var (first, last) = (late.Min(its => its.FirstValueDate), date.AddDays(-1));
        var ids = late.ConvertAll(its => its.Id.Value);
        var accruals = (await context.Accruals.AsNoTracking()
            .Where(row => ids.Contains(row.AccountId) && row.BusinessDate >= first && row.BusinessDate <= last)
            .OrderBy(row => row.AccountId).ThenBy(row => row.BusinessDate)
            .Select(row => new { row.AccountId, row.BusinessDate, row.RateSetNumber })
            .ToListAsync(cancellationToken)).ToLookup(row => row.AccountId);
        var sums = await _sums.Read(transaction, late.ConvertAll(its => new KeptAccount(its.Id, its.Account.Account.Currency)), first.AddDays(-1), cancellationToken);
        var rates = (await _rates.Read(late.Select(its => its.Product).ToHashSet(), first, last, cancellationToken)).ToDictionary(its => its.Product);
        return late.Zip(sums).ToDictionary(
            its => its.First.Id,
            its =>
            {
                var (account, itsRates) = (its.First, rates[its.First.Product]);
                var balances = DayBalances.OfARun(its.Second, account.Lines, account.FirstValueDate, last).ToDictionary(day => day.Day);
                return accruals[account.Id.Value].Where(accrual => accrual.BusinessDate >= account.FirstValueDate)
                    .Select(accrual => DayOf(account, date, balances[accrual.BusinessDate], itsRates, RateSetNumber.Of(accrual.RateSetNumber))).ToList();
            });
    }

    private static InterestAdjustmentDayRecord DayOf(LateAccount its, BusinessDate date, DayBalances balances, RatesOfARun rates, RateSetNumber ofTheAccrual)
    {
        var rate = rates.Dates[balances.Day];
        if (rate.RateSet != ofTheAccrual)
        {
            throw new InvalidOperationException($"The accrual of the account {its.Id} for {balances.Day} is by the rate set {ofTheAccrual}, and the one that held is {rate.RateSet}.");
        }

        return new InterestAdjustmentDayRecord
        {
            AccountId = its.Id.Value,
            BusinessDate = date,
            AccrualDate = balances.Day,
            Currency = its.Account.Account.Currency,
            BalanceBefore = balances.Before,
            BalanceAfter = balances.After,
            RateSetNumber = rate.RateSet.Value,
            Amount = DayInterest.Change(balances.Before, balances.After, rates.RateSets[rate.RateSet], rate.YearPart),
        };
    }

    private static InterestAdjustmentRecord AdjustmentOf(LateAccount its, BusinessDate date, List<InterestAdjustmentDayRecord> days)
    {
        var currency = its.Account.Account.Currency;
        return new InterestAdjustmentRecord
        {
            AccountId = its.Id.Value,
            BusinessDate = date,
            Currency = currency,
            Amount = days.Aggregate(UnroundedAmount.Zero(currency), (sum, day) => sum + day.Amount),
            FirstValueDate = its.FirstValueDate,
        };
    }

    /// <summary>Moves the accrued interest of the account by the interest adjustment, and leaves the date of its last accrual. It gives the GL amount.</summary>
    private static Money Move(AccruedInterestRecord? row, InterestAdjustmentRecord adjustment)
    {
        if (row is null)
        {
            throw new InvalidOperationException($"The account {adjustment.AccountId} earns interest and has no interest row: the accrual step of {adjustment.BusinessDate} has not ended.");
        }

        var before = row.Amount;
        row.Amount = before + adjustment.Amount;
        return AccruedMoney.OfAnAccrual(before, row.Amount);
    }

    /// <summary>An account that earns interest, and the lines that were booked to it on the business date with an earlier value date.</summary>
    private sealed record LateAccount(EarningAccount Account, BackDatedLines Lines)
    {
        public AccountId Id => Account.Id;

        public ProductCode Product => Account.Account.Product!;

        public BusinessDate FirstValueDate => Lines.ByValueDate[0].ValueDate;
    }
}
