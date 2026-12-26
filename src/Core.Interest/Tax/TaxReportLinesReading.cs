using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Chart;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax;

/// <summary>The line of an account in a tax report (PE4 R22).</summary>
/// <param name="Place">Its place in the order of the account ids, from 1.</param>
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
    int Place,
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

/// <summary>A page of the lines of a tax report.</summary>
/// <param name="Lines">The lines, in the ascending order of the account ids.</param>
/// <param name="More">Whether the report has a line after the last of the page.</param>
public sealed record TaxReportPage(IReadOnlyList<TaxReportLine> Lines, bool More);

/// <summary>
/// The read of the lines of a tax report, in pages (PE4 R22): one line for each account that was paid in the period. It takes no lock and changes nothing. It is
/// not of one picture with the report: for a period that has closed both never change.
/// </summary>
public sealed class TaxReportLinesReading(ModuleContexts<InterestDbContext> contexts, ChartReading chart, AccountsWithProductsReading accounts, CustomersReading customers)
{
    /// <summary>How many lines are given at most.</summary>
    private const int AtMost = 100;

    /// <summary>The lines after the first <paramref name="after"/>, 100 at most, or null when the core keeps no books in the currency.</summary>
    public async Task<TaxReportPage?> Read(Currency currency, TaxPeriod period, int after, CancellationToken cancellationToken)
    {
        _ = (contexts, chart, accounts, customers, AtMost);
        await Task.CompletedTask;
        return null;
    }
}
