using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R13 and PE2 R9: the rates of a product, and of every product, on a date.</summary>
public sealed class RatesReadingTests : ProductsFixture
{
    private static readonly YearPart OneDay = YearPart.Of(1, 365);

    [Test]
    public async Task A_product_pays_by_the_rate_set_that_holds_on_the_date()
    {
        await OnTheSharedDatabase();
        var code = await Product(Savings(await Deposits()));
        var first = Paying(code, OneDay, 1, Today, OneTier);

        Assert.That(await RatesOn(code, Today), Is.EqualTo(first));

        await Changed(2, code, Today.AddDays(4), Rates(4.38m));
        var second = Paying(code, OneDay, 2, Today.AddDays(4), Rates(4.38m));
        Assert.That(await RatesOn(code, Today.AddDays(3)), Is.EqualTo(first));
        Assert.That(await RatesOn(code, Today.AddDays(4)), Is.EqualTo(second));
        Assert.That(await RatesOn(code, BusinessDate.Of(2031, 1, 1)), Is.EqualTo(second));
    }

    [Test]
    public async Task The_tiers_are_given_in_the_order_of_their_places()
    {
        await OnTheSharedDatabase();
        var code = await Product(Savings(await Deposits(), ThreeTiers));

        Assert.That(await RatesOn(code, Today), Is.EqualTo(Paying(code, OneDay, 1, Today, ThreeTiers)));
    }

    [Test]
    public async Task A_product_that_pays_none_has_no_day_count_and_no_rate_set_on_any_date()
    {
        await OnTheSharedDatabase();
        var code = await Product(Plain(await Deposits()));

        var read = await RatesOn(code, Today);

        Assert.That(read, Is.EqualTo(new ReadRatesOutcome.Found(new ProductRates(code, Nzd, null))));
        Assert.That(((ReadRatesOutcome.Found)read).Rates.PaysInterest, Is.False);
    }

    [Test]
    public async Task Before_its_opening_a_product_is_not_open_and_a_code_that_none_has_is_unknown()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();

        foreach (var code in new[] { await Product(Savings(deposits)), await Product(Plain(deposits)) })
        {
            Assert.That(await RatesOn(code, Today.AddDays(-1)), Is.EqualTo(new ReadRatesOutcome.NotOpenOnDate(Today)));
        }

        Assert.That(await RatesOn(NewCode(), Today), Is.EqualTo(new ReadRatesOutcome.UnknownProduct()));
    }

    [Test]
    public async Task The_29th_of_February_is_a_day_like_any_other()
    {
        await OnTheSharedDatabase();
        var code = await Product(Savings(await Deposits()));

        Assert.That(await RatesOn(code, BusinessDate.Of(2032, 2, 29)), Is.EqualTo(Paying(code, OneDay, 1, Today, OneTier)));
    }

    [Test]
    public async Task The_part_of_a_year_is_that_of_the_day_count_of_the_product()
    {
        await InFastForward();
        DayCounts = new DayCounts(new Actual365(), new Test360());
        var test360 = DayCountWord.Of("test360");
        var code = await Product(Savings(await Deposits(), dayCount: test360));

        Assert.That(await RatesOn(code, BusinessDate.Of(2027, 3, 30)), Is.EqualTo(Paying(code, YearPart.Of(1, 360), 1, First, OneTier, test360)));
        Assert.That(await RatesOn(code, BusinessDate.Of(2027, 3, 31)), Is.EqualTo(Paying(code, YearPart.Of(0, 360), 1, First, OneTier, test360)));
    }

    [Test]
    public async Task A_day_count_that_the_core_no_longer_knows_is_a_fault()
    {
        await InFastForward();
        var known = DayCounts;
        DayCounts = new DayCounts(new Actual365(), new Test360());
        var deposits = await Deposits();
        var (code, other) = (await Product(Savings(deposits, dayCount: DayCountWord.Of("test360"))), await Product(Savings(deposits)));
        DayCounts = known;

        Assert.That(() => RatesOn(code, First), Throws.InvalidOperationException.With.Message.Contains("test360").And.Message.Contains(code.Value));
        Assert.That(() => RatesOn(First), Throws.InvalidOperationException);
        Assert.That(await RatesOn(other, First), Is.InstanceOf<ReadRatesOutcome.Found>());
        Assert.That((await Read(code)).Product.DayCount, Is.EqualTo(DayCountWord.Of("test360")));
    }

    [Test]
    public async Task Every_product_that_was_open_on_the_date_is_given_in_the_order_of_the_codes()
    {
        await InFastForward();
        var deposits = await Deposits();
        await OpenProduct(ProductCode.Of("SNZD"), Savings(deposits));
        await OpenProduct(ProductCode.Of("CNZD"), Plain(deposits));
        await OnDay(2);
        await OpenProduct(ProductCode.Of("HNZD"), Savings(deposits, ThreeTiers));
        await Changed(2, ProductCode.Of("SNZD"), Day(3), ProductsFixture.Rates(4.38m));
        var plain = new ProductRates(ProductCode.Of("CNZD"), Nzd, null);
        var tiered = Rates("HNZD", 1, Day(2), ThreeTiers);
        var savings = Rates("SNZD", 1, First, OneTier);

        Assert.That(await RatesOn(Day(1)), Is.EqualTo(new[] { plain, savings }));
        Assert.That(await RatesOn(Day(2)), Is.EqualTo(new[] { plain, tiered, savings }));
        Assert.That(await RatesOn(Day(3)), Is.EqualTo(new[] { plain, tiered, Rates("SNZD", 2, Day(3), ProductsFixture.Rates(4.38m)) }));
        Assert.That(await RatesOn(BusinessDate.Of(2027, 2, 28)), Is.Empty);

        ProductRates Rates(string code, int number, BusinessDate holdsFrom, Tiers tiers) =>
            new(ProductCode.Of(code), Nzd, new InterestOnDate(Actual365, OneDay, RateSetNumber.Of(number), holdsFrom, tiers, Interest(), Tax()));
    }

    [Test]
    public async Task Both_reads_are_answered_while_the_core_is_not_taking_business()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        var (one, all) = (await RatesOn(code, First), await RatesOn(First));
        await StartAlone();

        Assert.That(await RatesOn(code, First), Is.EqualTo(one));
        Assert.That(await RatesOn(First), Is.EqualTo(all));
        Assert.That(all, Has.Count.EqualTo(1));
    }

    private ReadRatesOutcome Paying(ProductCode code, YearPart part, int number, BusinessDate holdsFrom, Tiers tiers, DayCountWord? dayCount = null) =>
        new ReadRatesOutcome.Found(new ProductRates(code, Nzd, new InterestOnDate(dayCount ?? Actual365, part, RateSetNumber.Of(number), holdsFrom, tiers, Interest(), Tax())));
}
