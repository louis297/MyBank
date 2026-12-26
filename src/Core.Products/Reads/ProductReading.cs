using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Products.Reads;

/// <summary>A product (PE1 R6 and R8), with no rates.</summary>
/// <param name="Code">Its product code.</param>
/// <param name="Name">Its name.</param>
/// <param name="Currency">Its currency, which is that of every account under it.</param>
/// <param name="GlAccount">The GL account that its accounts stand under.</param>
/// <param name="PaysInterest">Whether it pays interest.</param>
/// <param name="DayCount">The word of its day count, when it pays interest.</param>
/// <param name="InterestGlAccounts">The GL accounts of its interest, when it pays interest. A product that was opened before there was interest names none (PE2 R8).</param>
/// <param name="TaxPayable">The GL account of its tax payable, when it pays interest. A product that was opened before tax was withheld names none (PE4 R4).</param>
/// <param name="DormancyPeriod">After how long an account of it that no customer has used becomes dormant, or null when it sets none (PE5 R4).</param>
/// <param name="OpenedOn">The business date on which it was opened.</param>
/// <param name="OpenedBy">The name of who opened it.</param>
/// <param name="OpenedAt">The system time at which it was opened.</param>
public sealed record Product(
    ProductCode Code,
    ProductName Name,
    Currency Currency,
    GlAccountNumber GlAccount,
    bool PaysInterest,
    DayCountWord? DayCount,
    InterestGlAccounts? InterestGlAccounts,
    GlAccountNumber? TaxPayable,
    DormancyPeriod? DormancyPeriod,
    BusinessDate OpenedOn,
    string OpenedBy,
    DateTimeOffset OpenedAt);

/// <summary>A rate set of a product (PE1 R10). The request id of the change that made it is told to nobody.</summary>
/// <param name="Number">Its number.</param>
/// <param name="HoldsFrom">The business date from which it holds.</param>
/// <param name="Span">How long it holds, as the rate sets of the product stand.</param>
/// <param name="Tiers">Its tiers.</param>
/// <param name="SetOn">The business date on which it was set.</param>
/// <param name="SetBy">The name of who set it.</param>
/// <param name="SetAt">The system time at which it was set.</param>
public sealed record RateSet(RateSetNumber Number, BusinessDate HoldsFrom, RateSetSpan Span, Tiers Tiers, BusinessDate SetOn, string SetBy, DateTimeOffset SetAt);

/// <summary>A product with every rate set of it, in the order of their numbers. One that pays none has none.</summary>
public sealed record ProductWithRates(Product Product, IReadOnlyList<RateSet> RateSets);

/// <summary>The reads of products (PE1 R8). They take no lock and change nothing, and are answered whatever the state of the business date.</summary>
public sealed class ProductReading(ModuleContexts<ProductsDbContext> contexts)
{
    /// <summary>Every product, in the order of the product codes as the binary collation orders them.</summary>
    public async Task<IReadOnlyList<Product>> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, cancellationToken);
    }

    /// <summary>The same in a picture of the caller, as part of it (PE2 R30).</summary>
    public async Task<IReadOnlyList<Product>> Read(ModuleTransaction picture, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        await using var context = picture.ProductsContext();
        return await Read(context, cancellationToken);
    }

    /// <summary>One product with its rate sets, or null when no product has the code.</summary>
    public async Task<ProductWithRates?> Read(ProductCode code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        await using var context = contexts.Create();
        if (await context.Products.AsNoTracking().SingleOrDefaultAsync(row => row.ProductCode == code.Value, cancellationToken) is not { } product)
        {
            return null;
        }

        // Nothing of the three is ever changed, and a rate set is written with its tiers. So the tiers of each rate set that is found are found
        // after it, and those of one that was written since are left out.
        var rateSets = await context.RateSets.AsNoTracking().Where(row => row.ProductCode == code.Value).OrderBy(row => row.RateSetNumber).ToListAsync(cancellationToken);
        var tiers = (await context.RateTiers.AsNoTracking().Where(row => row.ProductCode == code.Value).ToListAsync(cancellationToken)).ToLookup(row => row.RateSetNumber);
        var spans = RateSetCalendar.Spans(rateSets.Select(row => new RateSetStart(RateSetNumber.Of(row.RateSetNumber), row.HoldsFrom)));
        return new ProductWithRates(
            Of(product),
            rateSets.ConvertAll(row => new RateSet(
                RateSetNumber.Of(row.RateSetNumber), row.HoldsFrom, spans[RateSetNumber.Of(row.RateSetNumber)], tiers[row.RateSetNumber].Tiers(), row.SetOn, row.SetBy, row.SetAt)));
    }

    private static async Task<IReadOnlyList<Product>> Read(ProductsDbContext context, CancellationToken cancellationToken) =>
        (await context.Products.AsNoTracking().OrderBy(row => row.ProductCode).ToListAsync(cancellationToken)).ConvertAll(Of);

    private static Product Of(ProductRecord row) => new(
        ProductCode.Of(row.ProductCode),
        ProductName.Of(row.Name),
        row.Currency,
        GlAccountNumber.Of(row.GlAccountNumber),
        row.PaysInterest,
        row.DayCount is null ? null : DayCountWord.Of(row.DayCount),
        row.InterestGlAccounts(),
        row.TaxPayable(),
        row.DormancyPeriod(),
        row.OpenedOn,
        row.OpenedBy,
        row.OpenedAt);
}
