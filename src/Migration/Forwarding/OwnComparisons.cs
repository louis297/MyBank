using System.Globalization;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Interest.Comparisons;
using MyBank.Core.Interest.Tax;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Core.Ledger.Chart;
using MyBank.Migration.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Forwarding;

/// <summary>
/// MG8 R21: what the core says of its own books during a parallel run. EOD proves the books and compares neither the interest nor the tax, so a run asks for both
/// itself. It reads, and writes nothing.
/// </summary>
internal sealed class OwnComparisons(LastProofRunReading proofs, InterestComparing interest, TaxReportReading taxReports, ChartReading chart)
{
    /// <summary>What the core says once a date has closed: the line of it, and whether all three agree.</summary>
    /// <exception cref="RunRefused">The close of the date left no proof run.</exception>
    public async Task<(string Line, bool Agrees)> AfterTheClose(BusinessDate date, CancellationToken cancellationToken)
    {
        if (await proofs.Read(cancellationToken) is not { Found.Books: var books, RunOn: var provedOn } || provedOn != date)
        {
            throw new RunRefused($"{date} is closed, and the last proof run of the core is not of that date. The close of a date ends with one: look at what closed it.");
        }

        var ofTheInterest = await interest.Compare(cancellationToken);
        var ofTheTax = await OfTheTax(date, cancellationToken);
        return (
            string.Join(
                ' ',
                [
                    $"closed {date} books {Said(books == ProvedBooks.Agree)}",
                    $"interest {Said(ofTheInterest.Agrees, ofTheInterest.DifferingAccounts.ToString(CultureInfo.InvariantCulture))}",
                    .. ofTheTax.Select(report => $"tax {report.Currency} {Said(report.Agrees, PlainAmount.Text(report.Difference.Amount))}"),
                ]),
            books == ProvedBooks.Agree && ofTheInterest.Agrees && ofTheTax.All(report => report.Agrees));
    }

    /// <summary>The tax report of the calendar month of a date, for each ledger currency, in the order of their codes.</summary>
    public async Task<IReadOnlyList<TaxReport>> OfTheTax(BusinessDate date, CancellationToken cancellationToken)
    {
        var month = TaxPeriod.TryOf(date, date, out var period) ? period : throw new InvalidOperationException($"{date} lies in no month.");
        var reports = new List<TaxReport>();
        foreach (var kept in (await chart.Read(cancellationToken)).Currencies)
        {
            reports.Add(await taxReports.Read(kept.Currency, month, cancellationToken) ?? throw new InvalidOperationException($"The core keeps no books in {kept.Currency}."));
        }

        return reports;
    }

    /// <summary>The word, with by how much when it is a difference.</summary>
    private static string Said(bool agrees, string? by = null) => agrees ? "agrees" : by is null ? "differs" : $"differs {by}";
}
