using Microsoft.EntityFrameworkCore;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Products.Reads;

/// <summary>By what a product pays interest on a date (PE1 R13).</summary>
/// <param name="DayCount">The word of its day count.</param>
/// <param name="YearPart">The part of a year that the date counts as.</param>
/// <param name="RateSet">The number of the rate set that holds on the date.</param>
/// <param name="HoldsFrom">The business date from which that rate set holds.</param>
/// <param name="Tiers">Its tiers.</param>
/// <param name="GlAccounts">The GL accounts that the interest is booked to. None for a product that was opened before there was interest, whose accounts earn none (PE2 R8).</param>
public sealed record InterestOnDate(DayCountWord DayCount, YearPart YearPart, RateSetNumber RateSet, BusinessDate HoldsFrom, Tiers Tiers, InterestGlAccounts? GlAccounts);

/// <summary>What a product pays on a date (PE1 R13).</summary>
/// <param name="Product">Its product code.</param>
/// <param name="Currency">Its currency.</param>
/// <param name="Interest">By what it pays interest, or null when it pays none.</param>
public sealed record ProductRates(ProductCode Product, Currency Currency, InterestOnDate? Interest)
{
    public bool PaysInterest => Interest is not null;
}

/// <summary>What the read of the rates of one product on a date gave (PE1 R13).</summary>
public abstract record ReadRatesOutcome
{
    private ReadRatesOutcome()
    {
    }

    /// <summary>The product was open on the date.</summary>
    public sealed record Found(ProductRates Rates) : ReadRatesOutcome;

    /// <summary>The product was opened on this later date.</summary>
    public sealed record NotOpenOnDate(BusinessDate OpenedOn) : ReadRatesOutcome;

    /// <summary>No product has the code.</summary>
    public sealed record UnknownProduct : ReadRatesOutcome;
}

/// <summary>
/// The reads of the rates on a calendar date (PE1 R13). They take no lock and change nothing, and are answered whatever the state of the
/// business date. For a date that is not after the business date the answer never changes. A product whose day count the core does not know is a
/// fault: the core was composed without one that an earlier build knew.
/// </summary>
public sealed class RatesReading(ModuleContexts<ProductsDbContext> contexts, DayCounts dayCounts)
{
    /// <summary>What one product pays on the date.</summary>
    public async Task<ReadRatesOutcome> Read(ProductCode code, BusinessDate date, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        await using var context = contexts.Create();
        if (await context.Products.AsNoTracking().SingleOrDefaultAsync(row => row.ProductCode == code.Value, cancellationToken) is not { } product)
        {
            return new ReadRatesOutcome.UnknownProduct();
        }

        return product.OpenedOn > date
            ? new ReadRatesOutcome.NotOpenOnDate(product.OpenedOn)
            : new ReadRatesOutcome.Found((await On(context, [product], date, cancellationToken)).Single());
    }

    /// <summary>What every product that was open on the date pays on it, in the order of the product codes.</summary>
    public async Task<IReadOnlyList<ProductRates>> Read(BusinessDate date, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var products = await context.Products.AsNoTracking().Where(row => row.OpenedOn <= date).OrderBy(row => row.ProductCode).ToListAsync(cancellationToken);
        return await On(context, products, date, cancellationToken);
    }

    /// <summary>What each of these products pays on the date. All were open on it.</summary>
    private async Task<IReadOnlyList<ProductRates>> On(ProductsDbContext context, List<ProductRecord> products, BusinessDate date, CancellationToken cancellationToken)
    {
        // Nothing of the three tables is ever changed, and a rate set is written with its tiers: those of each rate set that is found are found after it.
        var codes = products.ConvertAll(product => product.ProductCode);
        var rateSets = await context.RateSets.AsNoTracking().Where(row => codes.Contains(row.ProductCode) && row.HoldsFrom <= date).ToListAsync(cancellationToken);
        var tiers = await context.RateTiers.AsNoTracking().Where(row => codes.Contains(row.ProductCode)).ToListAsync(cancellationToken);
        var (setsOf, tiersOf) = (rateSets.ToLookup(row => row.ProductCode), tiers.ToLookup(row => (row.ProductCode, row.RateSetNumber)));
        return products.ConvertAll(product => new ProductRates(
            ProductCode.Of(product.ProductCode),
            product.Currency,
            product.PaysInterest ? Interest(product, setsOf[product.ProductCode], number => tiersOf[(product.ProductCode, number.Value)].Tiers(), date) : null));
    }

    private InterestOnDate Interest(ProductRecord product, IEnumerable<RateSetRecord> rateSets, Func<RateSetNumber, Tiers> tiersOf, BusinessDate date)
    {
        var word = DayCountWord.Of(product.DayCount!);
        var dayCount = dayCounts.Find(word) ?? throw new InvalidOperationException($"The core knows no day count {word}, by which the product {product.ProductCode} pays interest.");
        var starts = rateSets.Select(row => new RateSetStart(RateSetNumber.Of(row.RateSetNumber), row.HoldsFrom)).ToList();
        var holding = RateSetCalendar.HoldingOn(starts, date) ?? throw new InvalidOperationException($"No rate set of the product {product.ProductCode} holds on {date}.");
        return new InterestOnDate(word, dayCount.On(date), holding, starts.Single(start => start.Number == holding).HoldsFrom, tiersOf(holding), product.InterestGlAccounts());
    }
}
