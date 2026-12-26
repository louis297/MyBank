using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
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
/// <param name="TaxPayable">The GL account that the tax on the interest is booked to. None for a product that was opened before tax was withheld, whose interest is paid in full (PE4 R4).</param>
public sealed record InterestOnDate(
    DayCountWord DayCount, YearPart YearPart, RateSetNumber RateSet, BusinessDate HoldsFrom, Tiers Tiers, InterestGlAccounts? GlAccounts, GlAccountNumber? TaxPayable);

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

/// <summary>By what a product pays interest on one date of a run (PE6 R6).</summary>
/// <param name="RateSet">The number of the rate set that holds on the date.</param>
/// <param name="YearPart">The part of a year that the date counts as.</param>
public sealed record RateOnADate(RateSetNumber RateSet, YearPart YearPart);

/// <summary>By what a product pays interest on each date of a run (PE6 R6).</summary>
/// <param name="Product">Its product code.</param>
/// <param name="Dates">One entry for each date of the run on which the product was open.</param>
/// <param name="RateSets">The tiers of each rate set that holds on one of those dates, and of no other.</param>
public sealed record RatesOfARun(ProductCode Product, IReadOnlyDictionary<BusinessDate, RateOnADate> Dates, IReadOnlyDictionary<RateSetNumber, Tiers> RateSets);

/// <summary>
/// The reads of the rates on a calendar date, and on each date of a run (PE1 R13, PE6 R6). They take no lock and change nothing, and are answered whatever the state of the
/// business date. For a date that is not after the business date the answer never changes. A product whose day count the core does not know is a
/// fault: the core was composed without one that an earlier build knew.
/// </summary>
public sealed class RatesReading(ModuleContexts<ProductsDbContext> contexts, DayCounts dayCounts)
{
    /// <summary>The largest number of products whose rates of a run of dates are read at once.</summary>
    public const int MostProducts = 100;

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

    /// <summary>
    /// By what each of these products pays interest on each date of a run, in the order of the product codes. A product that pays none, one that was opened
    /// after the run, and a code that no product has give nothing.
    /// </summary>
    /// <param name="products">From 1 to <see cref="MostProducts"/> product codes.</param>
    /// <param name="first">The first date of the run.</param>
    /// <param name="last">The last date of it, which is not before the first.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<IReadOnlyList<RatesOfARun>> Read(IReadOnlyCollection<ProductCode> products, BusinessDate first, BusinessDate last, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(products);
        if (products.Count is < 1 or > MostProducts)
        {
            throw new ArgumentException($"The rates of 1 to {MostProducts} products are read at once, not of {products.Count}.", nameof(products));
        }

        if (first > last)
        {
            throw new ArgumentException($"A run of dates does not end on {last} when it begins on {first}.", nameof(last));
        }

        await using var context = contexts.Create();
        var asked = products.Select(code => code.Value).ToList();
        var paying = await context.Products.AsNoTracking()
            .Where(row => asked.Contains(row.ProductCode) && row.PaysInterest && row.OpenedOn <= last)
            .OrderBy(row => row.ProductCode)
            .ToListAsync(cancellationToken);
        var (setsOf, tiersOf) = await RateSets(context, paying, last, cancellationToken);
        return paying.ConvertAll(product => Run(product, [.. setsOf[product.ProductCode]], number => tiersOf[(product.ProductCode, number.Value)].Tiers(), first, last));
    }

    /// <summary>What each of these products pays on the date. All were open on it.</summary>
    private async Task<IReadOnlyList<ProductRates>> On(ProductsDbContext context, List<ProductRecord> products, BusinessDate date, CancellationToken cancellationToken)
    {
        var (setsOf, tiersOf) = await RateSets(context, products, date, cancellationToken);
        return products.ConvertAll(product => new ProductRates(
            ProductCode.Of(product.ProductCode),
            product.Currency,
            product.PaysInterest ? Interest(product, setsOf[product.ProductCode], number => tiersOf[(product.ProductCode, number.Value)].Tiers(), date) : null));
    }

    /// <summary>The rate sets of these products that hold from the date or before, and the tiers of every rate set of theirs.</summary>
    private static async Task<(ILookup<string, RateSetRecord> SetsOf, ILookup<(string, int), RateTierRecord> TiersOf)> RateSets(
        ProductsDbContext context, List<ProductRecord> products, BusinessDate date, CancellationToken cancellationToken)
    {
        // Nothing of the three tables is ever changed, and a rate set is written with its tiers: those of each rate set that is found are found after it.
        var codes = products.ConvertAll(product => product.ProductCode);
        var rateSets = await context.RateSets.AsNoTracking().Where(row => codes.Contains(row.ProductCode) && row.HoldsFrom <= date).ToListAsync(cancellationToken);
        var tiers = await context.RateTiers.AsNoTracking().Where(row => codes.Contains(row.ProductCode)).ToListAsync(cancellationToken);
        return (rateSets.ToLookup(row => row.ProductCode), tiers.ToLookup(row => (row.ProductCode, row.RateSetNumber)));
    }

    private RatesOfARun Run(ProductRecord product, List<RateSetRecord> rateSets, Func<RateSetNumber, Tiers> tiersOf, BusinessDate first, BusinessDate last)
    {
        var (dayCount, starts) = (DayCountOf(product), StartsOf(rateSets));
        var dates = new Dictionary<BusinessDate, RateOnADate>();
        for (var date = product.OpenedOn > first ? product.OpenedOn : first; date <= last; date = date.AddDays(1))
        {
            dates.Add(date, new RateOnADate(HoldingOn(product, starts, date), dayCount.On(date)));
        }

        return new RatesOfARun(ProductCode.Of(product.ProductCode), dates, dates.Values.Select(its => its.RateSet).Distinct().ToDictionary(number => number, tiersOf));
    }

    private InterestOnDate Interest(ProductRecord product, IEnumerable<RateSetRecord> rateSets, Func<RateSetNumber, Tiers> tiersOf, BusinessDate date)
    {
        var (dayCount, starts) = (DayCountOf(product), StartsOf(rateSets));
        var holding = HoldingOn(product, starts, date);
        return new InterestOnDate(dayCount.Word, dayCount.On(date), holding, starts.Single(start => start.Number == holding).HoldsFrom, tiersOf(holding), product.InterestGlAccounts(), product.TaxPayable());
    }

    private IDayCount DayCountOf(ProductRecord product)
    {
        var word = DayCountWord.Of(product.DayCount!);
        return dayCounts.Find(word) ?? throw new InvalidOperationException($"The core knows no day count {word}, by which the product {product.ProductCode} pays interest.");
    }

    private static List<RateSetStart> StartsOf(IEnumerable<RateSetRecord> rateSets) =>
        [.. rateSets.Select(row => new RateSetStart(RateSetNumber.Of(row.RateSetNumber), row.HoldsFrom))];

    private static RateSetNumber HoldingOn(ProductRecord product, List<RateSetStart> starts, BusinessDate date) =>
        RateSetCalendar.HoldingOn(starts, date) ?? throw new InvalidOperationException($"No rate set of the product {product.ProductCode} holds on {date}.");
}
