using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Openings;
using MyBank.Core.Products.Rates;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Core.Products.Tests.Support;

/// <summary>
/// What the tests of Core.Products share: a test database; a clock that the test controls, which stands at 15:00 on 2027-03-01 in the bank's
/// time zone; and the use cases and the reads over both.
/// </summary>
public abstract class ProductsFixture
{
    /// <summary>The first business date of a core in fast-forward.</summary>
    protected static readonly BusinessDate First = BusinessDate.Of(2027, 3, 1);

    protected static readonly DateTimeOffset Afternoon = new(2027, 3, 1, 2, 0, 0, TimeSpan.Zero);

    protected static readonly Currency Nzd = Currency.FromCode("NZD");
    protected static readonly Currency Usd = Currency.FromCode("USD");

    protected static readonly DayCountWord Actual365 = DayCountWord.Of("actual365");

    /// <summary>One tier from zero at 3.65.</summary>
    protected static readonly Tiers OneTier = Rates(3.65m);

    /// <summary>The tiers of TNZD (R25).</summary>
    protected static readonly Tiers ThreeTiers = Tiers.Of(Tier(0m, 1.825m), Tier(10000m, 3.65m), Tier(50000m, 5.475m));

    /// <summary>The lock time-out of a use case that the test lets wait.</summary>
    protected static readonly TimeSpan Patient = TimeSpan.FromSeconds(30);

    /// <summary>The lock time-out of a use case that is to give up while the test holds the lock.</summary>
    protected static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(200);

    private readonly Dictionary<Currency, InterestGlAccounts> _interest = [];
    private readonly Dictionary<Currency, GlAccountNumber> _tax = [];

    private TestDatabase? _database;

    protected TestDatabase Database => _database ?? throw new InvalidOperationException("The test made no database.");

    /// <summary>The business date of the shared test database.</summary>
    protected static BusinessDate Today => FirstBusinessDate.Shared.Date;

    protected FakeTimeProvider Clock { get; } = new(Afternoon);

    /// <summary>The day counts that the core of the test knows: as the hosts compose them, unless the test has another.</summary>
    protected DayCounts DayCounts { get; set; } = DayCounts.OfTheNewCore;

    protected ListLogger<ProductOpening> OpeningLog { get; } = new();

    protected ListLogger<RateChanging> ChangeLog { get; } = new();

    /// <summary>After each test the history is whole (CL1 R31), and so are the runs of EOD (PE3 R30), the books (CL3 R28) and the products (PE1 R24).</summary>
    [TearDown]
    public async Task TheHistoryTheBooksAndTheProductsAreWhole()
    {
        if (_database is not null)
        {
            await using var database = _database;
            Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
            Assert.That(await EodRuns.Problems(database), Is.Empty);
            Assert.That(await InterestBooks.Problems(database), Is.Empty);
            Assert.That(await LedgerBooks.Problems(database), Is.Empty);
            Assert.That(await ProductBooks.Problems(database), Is.Empty);
        }
    }

    /// <summary>Makes the test's database, with no first business date.</summary>
    protected async Task Empty() => _database = await TestRun.FreshDatabase();

    /// <summary>Makes the test's database, a core in fast-forward that keeps its books in NZD, and in these currencies.</summary>
    protected async Task InFastForward(params Currency[] others)
    {
        _database = await TestRun.FreshDatabase(first: new FirstBusinessDate(First, CalendarMode.FastForward, Clock), currencies: [Nzd, .. others]);
        await OpenInterest([Nzd, .. others]);
    }

    /// <summary>Takes the shared test database, for a test that looks only at products of its own.</summary>
    protected async Task OnTheSharedDatabase()
    {
        _database = await TestRun.SharedDatabase();
        await OpenInterest(Nzd, Usd);
    }

    /// <summary>The GL accounts of interest that the test opened in a currency; in a core where none can be opened, two numbers that the chart does not have.</summary>
    protected InterestGlAccounts Interest(Currency? currency = null) =>
        _interest.GetValueOrDefault(currency ?? Nzd) ?? new InterestGlAccounts(GlAccountNumber.Of($"5010-{(currency ?? Nzd).Code}"), GlAccountNumber.Of($"2020-{(currency ?? Nzd).Code}"));

    /// <summary>The tax payable that the test opened in a currency; in a core where none can be opened, a number that the chart does not have.</summary>
    protected GlAccountNumber Tax(Currency? currency = null) => _tax.GetValueOrDefault(currency ?? Nzd) ?? GlAccountNumber.Of($"2030-{(currency ?? Nzd).Code}");

    private async Task OpenInterest(params Currency[] currencies)
    {
        foreach (var currency in currencies)
        {
            _interest[currency] = await Database.OpenInterestGlAccounts(currency, Clock);
            _tax[currency] = await Database.OpenTaxPayable(currency, Clock);
        }
    }

    /// <summary>Starts the close of the business date, and does not finish it: the core takes no business.</summary>
    protected async Task StartAlone() => Assert.That(await Closing().Start(First, CancellationToken.None), Is.InstanceOf<StartCloseOutcome.Started>());

    /// <summary>A day of a core in fast-forward, of which the first business date is day 1.</summary>
    protected static BusinessDate Day(int day) => First.AddDays(day - 1);

    /// <summary>Moves the business date on to a day of a core in fast-forward, by runs of EOD (PE3 R29).</summary>
    protected async Task OnDay(int day)
    {
        var picture = await new BusinessDateReading(LedgerStore.Contexts(Database.Core), Calendar, Clock).Picture(CancellationToken.None);
        await Database.MoveTheBusinessDateOn(Day(day).ToDateOnly().DayNumber - picture.Current!.Date.ToDateOnly().DayNumber, Clock);
    }

    private static BankCalendar Calendar { get; } = new(FirstBusinessDate.Zone, EodStartTime.Midnight);

    private BusinessDateClosing Closing() => new(Transactions(), Calendar, Clock, NullLogger<BusinessDateClosing>.Instance);

    protected BusinessDateTaking Taking => new(Calendar, Clock);

    protected ModuleTransactions Transactions(TimeSpan? lockTimeout = null) => LedgerStore.Transactions(Database.Core, lockTimeout);

    protected static Tier Tier(decimal from, decimal rate, Currency? currency = null) => Domain.Tier.Of(Money.Of(from, currency ?? Nzd), AnnualRate.Of(rate));

    /// <summary>One tier from zero at the rate.</summary>
    protected static Tiers Rates(decimal rate, Currency? currency = null) => Tiers.Of(Tier(0m, rate, currency));

    /// <summary>A product code that no other test has.</summary>
    protected static ProductCode NewCode() => ProductsFixtures.ProductCode();

    /// <summary>A liability that accounts stand under, of the test's own.</summary>
    protected Task<GlAccountNumber> Deposits(Currency? currency = null) => Database.OpenGlAccount(GlAccountType.Liability, currency ?? Nzd, hasSubledger: true, clock: Clock);

    /// <summary>
    /// A savings product: it pays interest in NZD, by actual/365, with one tier at 3.65 and with the GL accounts of interest and of tax that the test
    /// opened in its currency, unless the test says otherwise.
    /// </summary>
    protected ProductContent Savings(
        GlAccountNumber deposits, Tiers? tiers = null, string name = "Savings account", DayCountWord? dayCount = null, InterestGlAccounts? interest = null,
        GlAccountNumber? tax = null, DormancyPeriod? period = null) =>
        ProductContent.Of(
            ProductName.Of(name), (tiers ?? OneTier).Currency, deposits, true, dayCount ?? Actual365, tiers ?? OneTier, interest ?? Interest((tiers ?? OneTier).Currency),
            tax ?? Tax((tiers ?? OneTier).Currency), period);

    /// <summary>A plain product: it pays none.</summary>
    protected static ProductContent Plain(GlAccountNumber deposits, Currency? currency = null, DormancyPeriod? period = null) =>
        ProductContent.Of(ProductName.Of("Corporate account"), currency ?? Nzd, deposits, false, dormancyPeriod: period);

    protected Task<OpenProductOutcome> OpenProduct(ProductCode code, ProductContent content, string askedBy = "local", TimeSpan? lockTimeout = null, TimeProvider? time = null) =>
        new ProductOpening(Transactions(lockTimeout), Taking, DayCounts, new ChartReading(LedgerStore.Contexts(Database.Core)), time ?? Clock, OpeningLog)
            .Open(code, content, AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Opens a product of the test's own, and gives its code.</summary>
    protected async Task<ProductCode> Product(ProductContent content)
    {
        var code = NewCode();
        Assert.That(await OpenProduct(code, content), Is.EqualTo(new OpenProductOutcome.Opened()));
        return code;
    }

    /// <summary>A request id that no other test has.</summary>
    protected static RequestId NewRequest() => RequestId.Of(Guid.NewGuid().ToString("N"));

    protected Task<ChangeRatesOutcome> ChangeRates(
        RequestId request, ProductCode code, BusinessDate holdsFrom, Tiers tiers, string askedBy = "local", TimeSpan? lockTimeout = null, TimeProvider? time = null) =>
        new RateChanging(Transactions(lockTimeout), Taking, time ?? Clock, ChangeLog)
            .Change(request, new RateChange(code, holdsFrom, tiers), AskedBy.Of(askedBy), CancellationToken.None);

    /// <summary>Changes the rates of a product, and holds that the rate set got this number. Gives the request id.</summary>
    protected async Task<RequestId> Changed(int number, ProductCode code, BusinessDate holdsFrom, Tiers tiers)
    {
        var request = NewRequest();
        Assert.That(await ChangeRates(request, code, holdsFrom, tiers), Is.EqualTo(new ChangeRatesOutcome.Changed(RateSetNumber.Of(number))));
        return request;
    }

    protected ProductReading Products => new(ProductsStore.Contexts(Database.Core));

    protected Task<ReadRatesOutcome> RatesOn(ProductCode code, BusinessDate date) =>
        new RatesReading(ProductsStore.Contexts(Database.Core), DayCounts).Read(code, date, CancellationToken.None);

    /// <summary>What every product that was open on the date pays on it.</summary>
    protected Task<IReadOnlyList<ProductRates>> RatesOn(BusinessDate date) =>
        new RatesReading(ProductsStore.Contexts(Database.Core), DayCounts).Read(date, CancellationToken.None);

    protected async Task<ProductWithRates> Read(ProductCode code) =>
        await Products.Read(code, CancellationToken.None) ?? throw new InvalidOperationException($"The product {code} is not there.");

    /// <summary>
    /// A product as the bank opened one before there was interest (PE2 R8): it pays interest, and names no GL accounts of it. No use case opens one
    /// any more, so the test writes its rows itself, into a database of its own.
    /// </summary>
    protected Task<ProductCode> OldProduct(GlAccountNumber deposits) => OldProduct(deposits, null);

    /// <summary>
    /// A product of PE2 (PE4 R4), as the bank opened one before tax was withheld: it names the GL accounts of interest of the test, and no tax payable.
    /// </summary>
    protected Task<ProductCode> ProductOfPe2(GlAccountNumber deposits) => OldProduct(deposits, Interest());

    private async Task<ProductCode> OldProduct(GlAccountNumber deposits, InterestGlAccounts? interest)
    {
        var code = NewCode();
        await using var context = ProductsStore.Contexts(Database.Core).Create();
        context.Add(new ProductRecord
        {
            ProductCode = code.Value, Name = "Savings account", Currency = Nzd, GlAccountNumber = deposits.Value, PaysInterest = true, DayCount = "actual365", OpenedOn = First,
            OpenedBy = "local", OpenedAt = Afternoon, InterestExpenseGlAccountNumber = interest?.Expense.Value, InterestPayableGlAccountNumber = interest?.Payable.Value,
            InterestHasSubledger = interest is null ? null : false,
        });
        context.Add(new RateSetRecord { ProductCode = code.Value, RateSetNumber = 1, Currency = Nzd, HoldsFrom = First, SetOn = First, SetBy = "local", SetAt = Afternoon });
        context.Add(new RateTierRecord { ProductCode = code.Value, RateSetNumber = 1, Place = 1, Currency = Nzd, FromAmount = Money.Zero(Nzd), AnnualRate = 3.65m });
        await context.SaveChangesAsync();
        return code;
    }

    /// <summary>The row of a product, or null when it has none.</summary>
    protected async Task<ProductRecord?> ProductRow(ProductCode code)
    {
        await using var context = ProductsStore.Contexts(Database.Core).Create();
        return await context.Products.AsNoTracking().SingleOrDefaultAsync(row => row.ProductCode == code.Value);
    }

    /// <summary>The rows of the rate sets of a product, in the order of their numbers.</summary>
    protected async Task<IReadOnlyList<RateSetRecord>> RateSetRows(ProductCode code)
    {
        await using var context = ProductsStore.Contexts(Database.Core).Create();
        return await context.RateSets.AsNoTracking().Where(row => row.ProductCode == code.Value).OrderBy(row => row.RateSetNumber).ToListAsync();
    }

    /// <summary>The rows of the tiers of a rate set, each as its place, its amount and its rate.</summary>
    protected async Task<IReadOnlyList<(int Place, Money From, decimal Rate)>> TierRows(ProductCode code, int rateSet)
    {
        await using var context = ProductsStore.Contexts(Database.Core).Create();
        var rows = await context.RateTiers.AsNoTracking().Where(row => row.ProductCode == code.Value && row.RateSetNumber == rateSet).OrderBy(row => row.Place).ToListAsync();
        return rows.ConvertAll(row => (row.Place, row.FromAmount, row.AnnualRate));
    }
}
