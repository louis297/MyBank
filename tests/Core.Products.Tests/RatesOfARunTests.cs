using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Core.Products.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE6 R6: by what products pay interest on each date of a run.</summary>
public sealed class RatesOfARunTests : ProductsFixture
{
    private static readonly YearPart OneDay = YearPart.Of(1, 365);

    [Test]
    public async Task A_rate_that_changes_in_the_run_gives_each_date_its_rate_set_and_the_tiers_of_both_once()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        await Changed(2, code, Day(3), Rates(7.3m));

        var run = (await Run(1, 5, code)).Single();

        Assert.That(run.Product, Is.EqualTo(code));
        Assert.That(Text(run), Is.EqualTo(new[] { On(1, 1), On(2, 1), On(3, 2), On(4, 2), On(5, 2) }));
        Assert.That(run.RateSets, Is.EquivalentTo(new Dictionary<RateSetNumber, Tiers> { [RateSetNumber.Of(1)] = OneTier, [RateSetNumber.Of(2)] = Rates(7.3m) }));

        var before = (await Run(1, 2, code)).Single();
        Assert.That(before.RateSets.Keys, Is.EqualTo(new[] { RateSetNumber.Of(1) }), "the tiers of the rate sets that it names, and of no other");
    }

    [Test]
    public async Task For_each_date_it_gives_what_the_read_of_that_date_gives()
    {
        await InFastForward();
        var deposits = await Deposits();
        var codes = new[] { await Product(Savings(deposits)), await Product(Savings(deposits, ThreeTiers)) };
        await Changed(2, codes[0], Day(4), Rates(4.38m));
        await Changed(2, codes[1], Day(6), Rates(1m));
        await Changed(3, codes[1], Day(6), Rates(2m));

        var runs = await Run(1, 9, codes);

        Assert.That(runs.Select(run => run.Product), Is.EqualTo(codes.OrderBy(code => code.Value, StringComparer.Ordinal)));
        foreach (var run in runs)
        {
            Assert.That(run.Dates.Keys, Is.EquivalentTo(Enumerable.Range(1, 9).Select(Day)));
            foreach (var (date, rate) in run.Dates)
            {
                var alone = ((ReadRatesOutcome.Found)await RatesOn(run.Product, date)).Rates.Interest!;
                Assert.That((rate.RateSet, rate.YearPart, run.RateSets[rate.RateSet]), Is.EqualTo((alone.RateSet, alone.YearPart, alone.Tiers)), $"{run.Product} on {date}");
            }
        }
    }

    [Test]
    public async Task The_part_of_a_year_is_that_of_the_day_count_of_the_product()
    {
        await InFastForward();
        DayCounts = new DayCounts(new Actual365(), new FirstOfTheMonthTwice());
        var code = await Product(Savings(await Deposits(), dayCount: DayCountWord.Of("firsttwice")));

        var run = (await Run(1, 3, code)).Single();

        Assert.That(run.Dates.OrderBy(its => its.Key).Select(its => its.Value.YearPart), Is.EqualTo(new[] { YearPart.Of(2, 360), YearPart.Of(0, 360), YearPart.Of(1, 360) }));
    }

    [Test]
    public async Task A_product_has_no_date_before_it_was_opened()
    {
        await InFastForward();
        var deposits = await Deposits();
        var old = await Product(Savings(deposits));
        await OnDay(3);
        var code = await Product(Savings(deposits));

        Assert.That(Text((await Run(1, 5, code)).Single()), Is.EqualTo(new[] { On(3, 1), On(4, 1), On(5, 1) }));
        Assert.That((await Run(1, 2, code, old)).Select(run => run.Product), Is.EqualTo(new[] { old }), "it was not open on any date of the run");
    }

    [Test]
    public async Task A_product_that_pays_none_and_a_code_that_none_has_give_nothing()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var (plain, savings) = (await Product(Plain(deposits)), await Product(Savings(deposits)));

        var read = await Read([plain, NewCode(), savings], Today, Today);

        Assert.That(read.Select(run => run.Product), Is.EqualTo(new[] { savings }));
        Assert.That(await Read([plain, NewCode()], Today, Today), Is.Empty);
    }

    [Test]
    public async Task What_is_no_run_and_what_is_no_list_of_products_is_a_mistake_of_the_caller()
    {
        await OnTheSharedDatabase();

        Assert.That(() => Read([NewCode()], Today, Today.AddDays(-1)), Throws.ArgumentException);
        Assert.That(() => Read([], Today, Today), Throws.ArgumentException);
        Assert.That(() => Read([.. Enumerable.Range(0, 101).Select(_ => NewCode())], Today, Today), Throws.ArgumentException);
        Assert.That(await Read([.. Enumerable.Range(0, 100).Select(_ => NewCode())], Today, Today), Is.Empty);
    }

    private Task<IReadOnlyList<RatesOfARun>> Run(int first, int last, params ProductCode[] codes) => Read(codes, Day(first), Day(last));

    private Task<IReadOnlyList<RatesOfARun>> Read(IReadOnlyCollection<ProductCode> codes, BusinessDate first, BusinessDate last) =>
        new RatesReading(ProductsStore.Contexts(Database.Core), DayCounts).Read(codes, first, last, CancellationToken.None);

    private static IEnumerable<(BusinessDate Date, int RateSet, YearPart Part)> Text(RatesOfARun run) =>
        run.Dates.OrderBy(its => its.Key).Select(its => (its.Key, its.Value.RateSet.Value, its.Value.YearPart));

    private static (BusinessDate Date, int RateSet, YearPart Part) On(int day, int rateSet) => (Day(day), rateSet, OneDay);

    /// <summary>The second day count of PE2's tests: 2 days of 360 for the first day of a month, no day for the second, and 1 day of 360 for every other date.</summary>
    private sealed class FirstOfTheMonthTwice : IDayCount
    {
        public DayCountWord Word { get; } = DayCountWord.Of("firsttwice");

        public YearPart On(BusinessDate date) => YearPart.Of(date.ToDateOnly().Day switch { 1 => 2, 2 => 0, _ => 1 }, 360);
    }
}
