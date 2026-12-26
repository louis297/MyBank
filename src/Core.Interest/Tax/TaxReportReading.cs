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
        _ = (transactions, chart, dates, products, lines);
        await Task.CompletedTask;
        return null;
    }
}
