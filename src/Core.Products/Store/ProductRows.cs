using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Store;

/// <summary>The rows of a product and of its rates, as the types of Core.Products, and back.</summary>
internal static class ProductRows
{
    /// <summary>What was said of the product when it was opened.</summary>
    /// <param name="row">Its row.</param>
    /// <param name="firstTiers">The rows of the tiers of its first rate set: none for a product that pays none.</param>
    public static ProductContent Content(this ProductRecord row, IReadOnlyCollection<RateTierRecord> firstTiers) =>
        ProductContent.OfTheBank(
            ProductName.Of(row.Name),
            row.Currency,
            GlAccountNumber.Of(row.GlAccountNumber),
            row.PaysInterest,
            row.DayCount is null ? null : DayCountWord.Of(row.DayCount),
            firstTiers.Count == 0 ? null : firstTiers.Tiers(),
            row.InterestGlAccounts(),
            row.TaxPayable(),
            row.DormancyPeriod());

    /// <summary>The GL accounts of the interest of the product, or null when it names none: it pays no interest, or was opened before there was any (PE2 R8).</summary>
    public static InterestGlAccounts? InterestGlAccounts(this ProductRecord row) =>
        row is { InterestExpenseGlAccountNumber: { } expense, InterestPayableGlAccountNumber: { } payable } ? new(GlAccountNumber.Of(expense), GlAccountNumber.Of(payable)) : null;

    /// <summary>The tax payable of the product, or null when it names none: it pays no interest, or was opened before tax was withheld (PE4 R4).</summary>
    public static GlAccountNumber? TaxPayable(this ProductRecord row) => row.TaxPayableGlAccountNumber is { } number ? GlAccountNumber.Of(number) : null;

    /// <summary>The dormancy period of the product, or null when it sets none (PE5 R4).</summary>
    public static DormancyPeriod? DormancyPeriod(this ProductRecord row) => row.DormancyPeriodDays is { } days ? Domain.DormancyPeriod.Of(days) : null;

    /// <summary>The rows of the tiers of one rate set, as its tiers.</summary>
    public static Tiers Tiers(this IEnumerable<RateTierRecord> rows) =>
        Domain.Tiers.Of(rows.OrderBy(row => row.Place).Select(row => Tier.Of(row.FromAmount, AnnualRate.Of(row.AnnualRate))));

    /// <summary>Adds the rows of a rate set and of its tiers. The first rate set of a product has no request id, and every other has one.</summary>
    public static void AddRateSet(
        this ProductsDbContext context, ProductCode product, RateSetNumber number, BusinessDate holdsFrom, Tiers tiers, BusinessDate setOn, AskedBy setBy, DateTimeOffset setAt,
        RequestId? request = null)
    {
        context.RateSets.Add(new RateSetRecord
        {
            ProductCode = product.Value,
            RateSetNumber = number.Value,
            Currency = tiers.Currency,
            HoldsFrom = holdsFrom,
            SetOn = setOn,
            SetBy = setBy.Name,
            SetAt = setAt,
            RequestId = request?.Value,
        });
        context.RateTiers.AddRange(tiers.InOrder.Select((tier, at) => new RateTierRecord
        {
            ProductCode = product.Value,
            RateSetNumber = number.Value,
            Place = at + 1,
            Currency = tiers.Currency,
            FromAmount = tier.From,
            AnnualRate = tier.Rate.Value,
        }));
    }
}
