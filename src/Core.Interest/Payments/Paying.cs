using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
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
/// has accrued up to the close of the day before, and the tax of it is withheld (PE4 R16). It works in pages. A page is one module transaction, in which the
/// postings, the interest payments, the withholdings and the interest rows are written. Only the pay step of EOD calls it, before the accruals of the date are made.
/// </summary>
/// <remarks>It can be run again for the date any number of times: an account that was paid is found paid.</remarks>
public sealed class Paying
{
    private static readonly AskedBy Eod = AskedBy.Of("eod");

    private readonly ModuleContexts<InterestDbContext> _contexts;
    private readonly EarningPages _pages;
    private readonly TaxAssessing _tax;
    private readonly BankPostings _postings;
    private readonly BackDatedLinesReading _backDated;
    private readonly TimeProvider _time;
    private readonly Counter<long> _payments;
    private readonly Counter<long> _withholdings;
    private readonly ILogger<Paying> _logger;

    public Paying(
        ModuleTransactions transactions,
        ModuleContexts<InterestDbContext> contexts,
        RatesReading rates,
        AccountsWithProductsReading accounts,
        TaxAssessing tax,
        BankPostings postings,
        BackDatedLinesReading backDated,
        TimeProvider time,
        IMeterFactory meters,
        ILogger<Paying> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        (_contexts, _pages, _tax, _postings, _time, _logger) = (contexts, new EarningPages(transactions, rates, accounts), tax, postings, time, logger);
        _backDated = backDated;
        var meter = meters.Create(LedgerMeter.Name);
        _payments = meter.CreateCounter<long>(InterestMeter.Payments, description: "Interest payments that were made.");
        _withholdings = meter.CreateWithholdings();
    }

    /// <summary>How many accounts a page has at most.</summary>
    public int AccountsInAPage { get; init; } = EarningPages.UsualSize;

    /// <summary>Makes the interest payments of the business date, which is closing.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop: no further page is begun.</param>
    /// <param name="cancellationToken">Cuts off the page that is under way.</param>
    public async Task<PayOutcome> Pay(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        if (!InterestDue.On(date))
        {
            return new PayOutcome.Paid(0);
        }

        // What the page that is at work has withheld. A page may be run again, and is counted once it has committed.
        IReadOnlyList<Treatment> withheld = [];
        var pages = await _pages.GoThrough(date, AccountsInAPage, Page, PageDone, stopAsked, cancellationToken);
        return pages switch
        {
            PagesOutcome.Done => await Paid(date, cancellationToken),
            PagesOutcome.NotClosing not => new PayOutcome.NotClosing(not.Reason),
            PagesOutcome.Stopped => new PayOutcome.Stopped(),
            _ => new PayOutcome.TryAgainLater(),
        };

        async Task<int> Page(ModuleTransaction transaction, IReadOnlyList<EarningAccount> earning, CancellationToken token)
        {
            var written = await Write(transaction, date, earning, token);
            withheld = [.. written.Select(its => its.Payment.Tax?.Withheld.Treatment).OfType<Treatment>()];
            return written.Count;
        }

        void PageDone(int written)
        {
            _withholdings.Count(withheld);
            _payments.Add(written, new KeyValuePair<string, object?>(InterestMeter.Occasion, InterestMeter.Cycle));
            _logger.LogDebug("A page of the interest payments of the business date {BusinessDate} is done: {Count} were made.", date, written);
        }
    }

    private async Task<PayOutcome> Paid(BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = _contexts.Create();
        var count = await context.InterestPayments.LongCountAsync(row => row.BusinessDate == date && !row.OffCycle, cancellationToken);
        _logger.LogInformation("The interest that was due on the business date {BusinessDate} is paid: it has {Count} interest payments.", date, count);
        return new PayOutcome.Paid(count);
    }

    /// <summary>
    /// The work of a page: for each of its accounts that has something to be paid, the bank posting of the interest and that of the tax, with the interest payment,
    /// the withholding and the interest row.
    /// </summary>
    private async Task<IReadOnlyList<BookedPayment>> Write(ModuleTransaction transaction, BusinessDate date, IReadOnlyList<EarningAccount> earning, CancellationToken cancellationToken)
    {
        await using var context = transaction.InterestContext();
        var toPay = await WithTheirTax(transaction, date, await ToPay(transaction, context, date, earning, cancellationToken), cancellationToken);
        if (toPay.Count == 0)
        {
            return [];
        }

        if (await _postings.Post(transaction, [.. toPay.SelectMany(its => its.PostingsOn(date))], closing: date, Eod, cancellationToken) is not BankPostingsOutcome.Answered { Answers: var answers })
        {
            throw new InvalidOperationException($"The interest payments of the business date {date} were not booked, while it was closing.");
        }

        var booked = PaymentWriting.Booked(toPay, answers);
        await context.Write(booked, offCycle: false, Eod, _time.GetUtcNow(), cancellationToken);
        return booked;
    }

    /// <summary>The interest payments of these accounts, each with what is to be withheld from it when the product of its account names a tax payable.</summary>
    private async Task<IReadOnlyList<PaymentToMake>> WithTheirTax(
        ModuleTransaction transaction, BusinessDate date, IReadOnlyList<(EarningAccount Account, AccruedInterestRecord Row, Money Money)> toPay, CancellationToken cancellationToken)
    {
        var taxed = toPay.Where(its => its.Account.Interest.TaxPayable is not null).ToList();
        var assessed = await _tax.Assess(
            transaction, date, [.. taxed.Select(its => new InterestToTax(its.Account.Account.Customer, its.Account.Account.CustomerKind, its.Account.Interest.TaxPayable!, its.Money))], cancellationToken);
        var taxOf = taxed.Zip(assessed).ToDictionary(its => its.First.Account.Id, its => its.Second);
        return [.. toPay.Select(its => new PaymentToMake(its.Row, its.Money, its.Account.GlAccounts.Payable, taxOf.GetValueOrDefault(its.Account.Id)))];
    }

    /// <summary>
    /// The accounts of the page that are to be paid, each with its interest row and the money. Left out are those with nothing to pay, those that were paid on
    /// the date, those that have their accrual of the date, since their payment step is over, and those that the back-dated lines of the date took from.
    /// </summary>
    private async Task<List<(EarningAccount Account, AccruedInterestRecord Row, Money Money)>> ToPay(
        ModuleTransaction transaction, InterestDbContext context, BusinessDate date, IReadOnlyList<EarningAccount> earning, CancellationToken cancellationToken)
    {
        var ids = earning.Select(its => its.Id.Value).ToList();
        var rows = await context.AccruedInterest
            .Where(row => ids.Contains(row.AccountId)
                && !context.InterestPayments.Any(payment => payment.AccountId == row.AccountId && payment.BusinessDate == date)
                && !context.Accruals.Any(accrual => accrual.AccountId == row.AccountId && accrual.BusinessDate == date))
            .ToDictionaryAsync(row => row.AccountId, cancellationToken);
        var toPay = new List<(EarningAccount Account, AccruedInterestRecord Row, Money Money)>();
        foreach (var account in earning)
        {
            if (rows.GetValueOrDefault(account.Id.Value) is { } row && AccruedMoney.ToPay(row.Amount) is { } money)
            {
                toPay.Add((account, row, money));
            }
        }

        if (toPay.Count == 0)
        {
            return toPay;
        }

        // The adjustment step of the close takes back what these accounts have accrued and not earned (PE6 R14). What is left waits for the next interest payment.
        var tookFrom = (await _backDated.ReadOf(transaction, date, toPay.ConvertAll(its => its.Account.Id), cancellationToken))
            .Where(DayBalances.AnyIsLower).Select(its => its.Account).ToHashSet();
        return toPay.FindAll(its => !tookFrom.Contains(its.Account.Id));
    }
}
