using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Proofs;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Interest.Comparisons;
using MyBank.Core.Interest.Payments;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Ledger.Batches;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Migration.Domain;
using MyBank.Migration.Forwarding;
using MyBank.Primitives;

namespace MyBank.Migration.Comparing;

/// <summary>
/// The new core's side of a parallel run (MG8 R23): what it holds of each account once every date is closed, and what it says of its own books. It writes nothing, and
/// nothing is booked while it reads unless an operator books.
/// </summary>
internal sealed class CoreAfterARun(
    BatchReading batches,
    BusinessDateReading dates,
    AccountReading accounts,
    InterestPaymentsReading payments,
    ProductReading products,
    RatesReading rates,
    SubledgerComparing subledger,
    InterestComparing interest,
    OwnComparisons own)
{
    /// <summary>Why the core is not at the end of the run, or null when it is.</summary>
    public async Task<string?> WhyNot(Package package, DatesOfARun run, CancellationToken cancellationToken)
    {
        if (BatchOfAPackage.WhyNot(package, await batches.Read(package.Batch, cancellationToken)) is { } why)
        {
            return why;
        }

        var (date, after) = ((await dates.Picture(cancellationToken)).Current?.Date, run.Last.AddDays(1));
        return date == after ? null : $"business-date: that of the core is {date}. The last date of this run is {run.Last}, and its accounts are compared when it is closed and {after} is not.";
    }

    /// <summary>What the core holds of an account that it took on, with its interest payments after a day.</summary>
    public async Task<CoreSide> Of(AccountNumber number, BusinessDate after, CancellationToken cancellationToken)
    {
        var found = await accounts.Read(number, cancellationToken) ?? throw new RunRefused($"account {number}: the core has none with this number, and the package brought it.");
        var paid = new List<InterestPayment>();
        InterestPaymentPage page;
        do
        {
            page = (await payments.Read(number, paid.Count == 0 ? 0 : paid[^1].Id.Value, cancellationToken))!;
            paid.AddRange(page.Payments);
        }
        while (page.More);

        return new CoreSide(
            found.Balance.State,
            found.Balance.Kept.Amount,
            found.Balance.OnHold.Amount,
            [.. paid.Where(payment => payment.Date > after).Select(payment => new PaymentOnADate(payment.Date, payment.Amount.Amount, payment.Withholding?.Tax.Amount ?? 0))]);
    }

    /// <summary>The dormancy period of each product in days, or null for one that sets none. A product never changes.</summary>
    public async Task<IReadOnlyDictionary<ProductCode, int?>> DormancyPeriods(CancellationToken cancellationToken) =>
        (await products.Read(cancellationToken)).ToDictionary(product => product.Code, product => product.DormancyPeriod?.Days);

    /// <summary>
    /// The rate that each of some products pays on the whole of a balance, for each date of a run before the payment date, in percent. A product that pays no interest has
    /// none. One that pays by tiers is refused: the comparison has no rule for it.
    /// </summary>
    public async Task<IReadOnlyDictionary<ProductCode, IReadOnlyDictionary<BusinessDate, decimal>>> Rates(
        IReadOnlyCollection<ProductCode> codes, DatesOfARun run, CancellationToken cancellationToken)
    {
        var found = new Dictionary<ProductCode, IReadOnlyDictionary<BusinessDate, decimal>>();
        foreach (var page in codes.Chunk(RatesReading.MostProducts).Where(_ => run.DaysBeforeThePayment > 0))
        {
            foreach (var product in await rates.Read(page, run.First, run.PaymentDate.AddDays(-1), cancellationToken))
            {
                found.Add(product.Product, product.Dates.ToDictionary(date => date.Key, date => product.RateSets[date.Value.RateSet].InOrder is [var only]
                    ? only.Rate.Value
                    : throw new RunRefused($"product {product.Product}: the core pays it by tiers on {date.Key}, and the package names no rate for it. No rule holds what it pays.")));
            }
        }

        return found;
    }

    /// <summary>The comparisons of the core's own books, as they stand.</summary>
    public async Task<IReadOnlyList<OwnComparison>> OwnBooks(CancellationToken cancellationToken)
    {
        var (ofTheSubledger, ofTheInterest) = (await subledger.Compare(cancellationToken), await interest.Compare(cancellationToken));
        return [new OwnComparison("subledger", ofTheSubledger.Agrees, ofTheSubledger.DifferingAccounts), new OwnComparison("interest", ofTheInterest.Agrees, ofTheInterest.DifferingAccounts)];
    }

    /// <summary>The tax report of each calendar month of the run, for each ledger currency.</summary>
    public async Task<IReadOnlyList<TaxOfAMonth>> Tax(DatesOfARun run, CancellationToken cancellationToken)
    {
        var months = new List<TaxOfAMonth>();
        for (var month = FirstOfTheMonth(run.First); month <= run.Last; month = FirstOfTheMonth(month.AddDays(31)))
        {
            months.AddRange((await own.OfTheTax(month, cancellationToken)).Select(report => new TaxOfAMonth(report.Currency, month, report.Difference.Amount)));
        }

        return [.. months.OrderBy(its => its.Currency.Code, StringComparer.Ordinal).ThenBy(its => its.Month)];
    }

    private static BusinessDate FirstOfTheMonth(BusinessDate date) => BusinessDate.Of(date.ToDateOnly().Year, date.ToDateOnly().Month, 1);
}
