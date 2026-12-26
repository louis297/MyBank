using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Postings;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Domain;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Ledger;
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
public sealed class Paying
{
    private static readonly AskedBy Eod = AskedBy.Of("eod");

    private readonly ModuleContexts<InterestDbContext> _contexts;
    private readonly EarningPages _pages;
    private readonly BankPostings _postings;
    private readonly TimeProvider _time;
    private readonly Counter<long> _payments;
    private readonly ILogger<Paying> _logger;

    public Paying(
        ModuleTransactions transactions,
        ModuleContexts<InterestDbContext> contexts,
        RatesReading rates,
        AccountsWithProductsReading accounts,
        TaxAssessing tax,
        BankPostings postings,
        TimeProvider time,
        IMeterFactory meters,
        ILogger<Paying> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        _ = tax;
        (_contexts, _pages, _postings, _time, _logger) = (contexts, new EarningPages(transactions, rates, accounts), postings, time, logger);
        _payments = meters.Create(LedgerMeter.Name).CreateCounter<long>(InterestMeter.Payments, description: "Interest payments that were made.");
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

        var pages = await _pages.GoThrough(date, AccountsInAPage, (transaction, earning, token) => Write(transaction, date, earning, token), PageDone, stopAsked, cancellationToken);
        return pages switch
        {
            PagesOutcome.Done => await Paid(date, cancellationToken),
            PagesOutcome.NotClosing not => new PayOutcome.NotClosing(not.Reason),
            PagesOutcome.Stopped => new PayOutcome.Stopped(),
            _ => new PayOutcome.TryAgainLater(),
        };

        void PageDone(int written)
        {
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

    /// <summary>The work of a page: one bank posting for each of its accounts that has something to be paid, with its interest payment and its interest row.</summary>
    private async Task<int> Write(ModuleTransaction transaction, BusinessDate date, IReadOnlyList<EarningAccount> earning, CancellationToken cancellationToken)
    {
        await using var context = transaction.InterestContext();
        var toPay = await ToPay(context, date, earning, cancellationToken);
        if (toPay.Count == 0)
        {
            return 0;
        }

        var asked = toPay.ConvertAll(its => PaymentWriting.PostingOf(date, its.Account.Id, its.Money, its.Account.GlAccounts));
        if (await _postings.Post(transaction, asked, closing: date, Eod, cancellationToken) is not BankPostingsOutcome.Answered { Answers: var answers })
        {
            throw new InvalidOperationException($"The interest payments of the business date {date} were not booked, while it was closing.");
        }

        var written = 0;
        foreach (var ((_, row, money), answer) in toPay.Zip(answers))
        {
            switch (answer)
            {
                case BankPostingAnswer.Posted posted:
                    context.Pay(row, money, posted, offCycle: false, Eod, _time.GetUtcNow());
                    written++;
                    break;
                case BankPostingAnswer.AlreadyPosted:
                    // Another run has paid the account since its interest row was read here.
                    break;
                default:
                    throw new InvalidOperationException($"An interest payment of the business date {date} could not be booked: {answer}.");
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        return written;
    }

    /// <summary>
    /// The accounts of the page that are to be paid, each with its interest row and the money. Left out are those with nothing to pay, those that were paid on
    /// the date, and those that have their accrual of the date: their payment step is over.
    /// </summary>
    private static async Task<List<(EarningAccount Account, AccruedInterestRecord Row, Money Money)>> ToPay(
        InterestDbContext context, BusinessDate date, IReadOnlyList<EarningAccount> earning, CancellationToken cancellationToken)
    {
        var ids = earning.Select(its => its.Id.Value).ToList();
        var rows = await context.AccruedInterest
            .Where(row => ids.Contains(row.AccountId)
                && !context.InterestPayments.Any(payment => payment.AccountId == row.AccountId && payment.BusinessDate == date)
                && !context.Accruals.Any(accrual => accrual.AccountId == row.AccountId && accrual.BusinessDate == date))
            .ToDictionaryAsync(row => row.AccountId, cancellationToken);
        var toPay = new List<(EarningAccount, AccruedInterestRecord, Money)>();
        foreach (var account in earning)
        {
            if (rows.GetValueOrDefault(account.Id.Value) is { } row && AccruedMoney.ToPay(row.Amount) is { } money)
            {
                toPay.Add((account, row, money));
            }
        }

        return toPay;
    }
}
