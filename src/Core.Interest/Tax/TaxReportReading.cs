using Microsoft.EntityFrameworkCore;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax;

/// <summary>The lines of the kind <c>tax</c> of a GL account that were booked in the period of a tax report.</summary>
/// <param name="GlAccount">The GL account, which a product of the currency names as its tax payable.</param>
/// <param name="Credits">The sum of its credit lines.</param>
/// <param name="Debits">The sum of its debit lines.</param>
public sealed record TaxOfAGlAccount(GlAccountNumber GlAccount, Money Credits, Money Debits);

/// <summary>A tax report (PE4 R21): what the bank paid and withheld in one currency and one period, against what the GL has booked of it.</summary>
/// <param name="Currency">The currency.</param>
/// <param name="Period">The period.</param>
/// <param name="PeriodClosed">Whether the last date of the period is before the business date. The figures of such a period never change.</param>
/// <param name="Interest">The interest that tax was worked out from: that of the interest payments that were not exempt.</param>
/// <param name="TaxWithheld">The sum of the tax of the withholdings.</param>
/// <param name="ExemptInterest">The interest of the interest payments that were exempt.</param>
/// <param name="InterestPayments">How many interest payments were counted: those of the currency and the period that have a withholding.</param>
/// <param name="Lines">How many accounts have one of them.</param>
/// <param name="GlAccounts">Each GL account that a product of the currency names as its tax payable, in the order of the GL account numbers.</param>
public sealed record TaxReport(
    Currency Currency,
    TaxPeriod Period,
    bool PeriodClosed,
    Money Interest,
    Money TaxWithheld,
    Money ExemptInterest,
    int InterestPayments,
    int Lines,
    IReadOnlyList<TaxOfAGlAccount> GlAccounts)
{
    /// <summary>The tax in the GL: the credits less the debits of the list.</summary>
    public Money TaxInGl => GlAccounts.Aggregate(Money.Zero(Currency), (sum, its) => sum + its.Credits - its.Debits);

    /// <summary>The tax withheld less the tax in the GL.</summary>
    public Money Difference => TaxWithheld - TaxInGl;

    /// <summary>Whether the two agree. A difference is a result, and no fault.</summary>
    public bool Agrees => Difference.Amount == 0;
}

/// <summary>
/// The read of a tax report (PE4 R21), in one picture. It takes no lock and changes nothing, and is answered whatever the state of the business date. The tax
/// withheld is added up from the withholdings, which Core.Interest writes, and the tax in the GL from the postings of the ledger.
/// </summary>
public sealed class TaxReportReading(ModuleTransactions transactions, ChartReading chart, BusinessDateReading dates, ProductReading products, LinesOfAKindReading lines)
{
    /// <summary>The report, or null when the core keeps no books in the currency.</summary>
    public async Task<TaxReport?> Read(Currency currency, TaxPeriod period, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(period);

        // Both are read before the picture is taken, and what they say still holds in it: a ledger currency stays one, and the business date only moves on.
        if (!await chart.KeepsBooksIn(currency, cancellationToken))
        {
            return null;
        }

        var closed = (await dates.Picture(cancellationToken)).Current is { Date: var today } && period.Last < today;
        return await transactions.Picture((picture, token) => Read(picture, currency, period, closed, token), cancellationToken);
    }

    private async Task<TaxReport> Read(ModuleTransaction picture, Currency currency, TaxPeriod period, bool closed, CancellationToken cancellationToken)
    {
        await using var context = picture.InterestContext();
        var sums = await context.CountedIn(currency, period)
            .GroupBy(_ => 1)
            .Select(its => new
            {
                Interest = its.Sum(row => row.Exempt ? 0m : row.Interest),
                Tax = its.Sum(row => row.Tax),
                ExemptInterest = its.Sum(row => row.Exempt ? row.Interest : 0m),
                Payments = its.Count(),
                Accounts = its.Select(row => row.AccountId).Distinct().Count(),
            })
            .SingleOrDefaultAsync(cancellationToken);
        return new TaxReport(
            currency,
            period,
            closed,
            Money.Of(sums?.Interest ?? 0m, currency),
            Money.Of(sums?.Tax ?? 0m, currency),
            Money.Of(sums?.ExemptInterest ?? 0m, currency),
            sums?.Payments ?? 0,
            sums?.Accounts ?? 0,
            await InTheGl(picture, currency, period, cancellationToken));
    }

    /// <summary>What the ledger has booked of the kind <c>tax</c> in the period, for each GL account that a product of the currency names as its tax payable.</summary>
    private async Task<IReadOnlyList<TaxOfAGlAccount>> InTheGl(ModuleTransaction picture, Currency currency, TaxPeriod period, CancellationToken cancellationToken)
    {
        var payables = (await products.Read(picture, cancellationToken))
            .Where(product => product.Currency == currency && product.TaxPayable is not null)
            .Select(product => product.TaxPayable!)
            .Distinct()
            .OrderBy(payable => payable.Value, StringComparer.Ordinal);
        var booked = new List<TaxOfAGlAccount>();
        foreach (var payable in payables)
        {
            var its = await lines.Read(picture, payable, PostingKind.Tax, (period.First, period.Last), cancellationToken)
                ?? throw new InvalidOperationException($"A product names the tax payable {payable}, and the chart does not have it.");
            booked.Add(new TaxOfAGlAccount(payable, its.Credits, its.Debits));
        }

        return booked;
    }
}
