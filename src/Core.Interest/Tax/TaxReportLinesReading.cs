using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax;

/// <summary>The line of an account in a tax report (PE4 R22).</summary>
/// <param name="Account">The account.</param>
/// <param name="Customer">Its customer, with its kind and its name.</param>
/// <param name="TaxNumber">The tax number of the tax data by which the last interest payment was taxed, or null when it had none.</param>
/// <param name="Interest">The interest of its interest payments of the period that were not exempt.</param>
/// <param name="TaxWithheld">The tax that was withheld from them.</param>
/// <param name="ExemptInterest">The interest of those that were exempt.</param>
/// <param name="InterestPayments">How many interest payments it had in the period.</param>
/// <param name="LastPaidOn">The business date of the last of them.</param>
/// <param name="Treatment">How the last of them was taxed.</param>
/// <param name="Rate">The rate of the last of them that was not exempt, or null when all were.</param>
public sealed record TaxReportLine(
    AccountNumber Account,
    CustomerOfAList Customer,
    TaxNumber? TaxNumber,
    Money Interest,
    Money TaxWithheld,
    Money ExemptInterest,
    int InterestPayments,
    BusinessDate LastPaidOn,
    Treatment Treatment,
    TaxRate? Rate);

/// <summary>What the read of the lines of a tax report gave (PE4 R22).</summary>
public abstract record TaxReportLinesAnswer
{
    private TaxReportLinesAnswer()
    {
    }

    /// <summary>A page of the lines. It may have none.</summary>
    public sealed record Found(TaxReportPage Page) : TaxReportLinesAnswer;

    /// <summary>The core keeps no books in the currency.</summary>
    public sealed record UnknownCurrency : TaxReportLinesAnswer;

    /// <summary>No account has the number to read after.</summary>
    public sealed record UnknownAccount : TaxReportLinesAnswer;
}

/// <summary>A page of the lines of a tax report.</summary>
/// <param name="Lines">The lines, in the ascending order of the account ids.</param>
/// <param name="More">Whether the report has a line after the last of the page.</param>
public sealed record TaxReportPage(IReadOnlyList<TaxReportLine> Lines, bool More);

/// <summary>
/// The read of the lines of a tax report, in pages (PE4 R22): one line for each account that was paid in the period. It takes no lock and changes nothing. It is
/// not of one picture with the report: for a period that has closed both never change. A page begins after an account and not after a number of lines, so in a period that
/// has not closed no line is given twice when an account is paid between two pages.
/// </summary>
public sealed class TaxReportLinesReading(
    ModuleContexts<InterestDbContext> contexts, ChartReading chart, AccountReading account, AccountsWithProductsReading accounts, CustomersReading customers)
{
    /// <summary>How many lines are given at most.</summary>
    private const int AtMost = 100;

    /// <summary>The lines of the accounts that come after an account in the order of the account ids, or the first ones, 100 at most.</summary>
    /// <param name="currency">The currency.</param>
    /// <param name="period">The period.</param>
    /// <param name="after">The account number of the account, which need not have a line, or null.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<TaxReportLinesAnswer> Read(Currency currency, TaxPeriod period, AccountNumber? after, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(period);
        if (!await chart.KeepsBooksIn(currency, cancellationToken))
        {
            return new TaxReportLinesAnswer.UnknownCurrency();
        }

        // Every account id is above zero.
        var above = 0L;
        if (after is not null)
        {
            if (await account.Read(after, cancellationToken) is not { Id: var id })
            {
                return new TaxReportLinesAnswer.UnknownAccount();
            }

            above = id.Value;
        }

        return new TaxReportLinesAnswer.Found(await Page(currency, period, above, cancellationToken));
    }

    /// <summary>The lines of the accounts with a higher account id than this one.</summary>
    private async Task<TaxReportPage> Page(Currency currency, TaxPeriod period, long above, CancellationToken cancellationToken)
    {
        // One more than a page holds says whether there are more.
        await using var context = contexts.Create();
        var rows = await context.CountedIn(currency, period)
            .Where(row => row.AccountId > above)
            .GroupBy(row => row.AccountId)
            .Select(its => new
            {
                AccountId = its.Key,
                Interest = its.Sum(row => row.Exempt ? 0m : row.Interest),
                Tax = its.Sum(row => row.Tax),
                ExemptInterest = its.Sum(row => row.Exempt ? row.Interest : 0m),
                Payments = its.Count(),
                Last = its.Max(row => row.InterestPaymentId),
                LastTaxed = its.Max(row => row.Exempt ? null : (long?)row.InterestPaymentId),
            })
            .OrderBy(row => row.AccountId)
            .Take(AtMost + 1)
            .Join(context.InterestPayments, its => its.Last, payment => payment.InterestPaymentId, (its, payment) => new { Of = its, PaidOn = payment.BusinessDate })
            .Join(context.Withholdings, its => its.Of.Last, tax => tax.InterestPaymentId, (its, tax) => new { its.Of, its.PaidOn, tax.CustomerNumber, tax.TaxDataNumber, tax.Treatment })
            .LeftJoin(
                context.Withholdings, its => its.Of.LastTaxed, tax => tax.InterestPaymentId, (its, tax) => new { its.Of, its.PaidOn, its.CustomerNumber, its.TaxDataNumber, its.Treatment, tax!.Rate })
            .LeftJoin(
                context.CustomerTaxData,
                its => new { its.CustomerNumber, its.TaxDataNumber },
                data => new { data.CustomerNumber, TaxDataNumber = (int?)data.TaxDataNumber },
                (its, data) => new { its.Of, its.PaidOn, its.Treatment, its.Rate, data!.TaxNumber })
            .OrderBy(its => its.Of.AccountId)
            .ToListAsync(cancellationToken);
        var page = rows.Take(AtMost).ToList();
        if (page.Count == 0)
        {
            return new TaxReportPage([], More: false);
        }

        var accountOf = (await accounts.Read([.. page.Select(its => AccountId.Of(its.Of.AccountId))], cancellationToken)).ToDictionary(its => its.Id.Value);
        var customerOf = (await customers.Read([.. accountOf.Values.Select(its => its.Customer).Distinct()], cancellationToken)).ToDictionary(its => its.Number);
        return new TaxReportPage(
            [
                .. page.Select(its => new TaxReportLine(
                    accountOf[its.Of.AccountId].Number,
                    customerOf[accountOf[its.Of.AccountId].Customer],
                    its.TaxNumber is { } number ? TaxNumber.Of(number) : null,
                    Money.Of(its.Of.Interest, currency),
                    Money.Of(its.Of.Tax, currency),
                    Money.Of(its.Of.ExemptInterest, currency),
                    its.Of.Payments,
                    its.PaidOn,
                    its.Treatment,
                    its.Rate is { } rate ? TaxRate.Of(rate) : null)),
            ],
            rows.Count > AtMost);
    }
}
