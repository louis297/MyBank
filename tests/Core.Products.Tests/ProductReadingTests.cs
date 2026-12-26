using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Openings;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Tests.Support;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R8 and PE5 R4: reading products.</summary>
public sealed class ProductReadingTests : ProductsFixture
{
    [Test]
    public async Task A_product_that_pays_interest_is_read_with_its_rate_sets()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var code = await Product(Savings(deposits));

        var read = await Read(code);

        Assert.That(read.Product, Is.EqualTo(new Product(code, ProductName.Of("Savings account"), Nzd, deposits, true, Actual365, Interest(), Tax(), null, Today, "local", Afternoon)));
        Assert.That(read.RateSets, Is.EqualTo(new[] { new RateSet(RateSetNumber.First, Today, new RateSetSpan.NothingEndsIt(), OneTier, Today, "local", Afternoon) }));
    }

    [Test]
    public async Task A_product_that_pays_none_is_read_with_no_day_count_and_no_rate_set()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var code = await Product(Plain(deposits));

        var read = await Read(code);

        Assert.That(read.Product, Is.EqualTo(new Product(code, ProductName.Of("Corporate account"), Nzd, deposits, false, null, null, null, null, Today, "local", Afternoon)));
        Assert.That(read.RateSets, Is.Empty);
    }

    /// <summary>PE2 R8 and R9: nothing gives a product that was opened before there was interest its GL accounts.</summary>
    [Test]
    public async Task A_product_that_was_opened_before_there_was_interest_is_read_with_no_GL_accounts_of_interest()
    {
        await InFastForward();
        var deposits = await Deposits();
        var code = await OldProduct(deposits);

        var read = await Read(code);

        Assert.That((read.Product.PaysInterest, read.Product.DayCount, read.Product.InterestGlAccounts), Is.EqualTo((true, Actual365, (InterestGlAccounts?)null)));
        Assert.That(read.RateSets.Single().Tiers, Is.EqualTo(OneTier));
        Assert.That(await Products.Read(CancellationToken.None), Is.EqualTo(new[] { read.Product }));
        Assert.That(await RatesOn(code, First), Is.EqualTo(new ReadRatesOutcome.Found(
            new ProductRates(code, Nzd, new InterestOnDate(Actual365, YearPart.Of(1, 365), RateSetNumber.First, First, OneTier, null, null)))));
        Assert.That(await OpenProduct(code, Savings(deposits)), Is.InstanceOf<OpenProductOutcome.OpenOtherwise>()
            .With.Property(nameof(OpenProductOutcome.OpenOtherwise.Content)).Property(nameof(ProductContent.InterestGlAccounts)).Null);
    }

    /// <summary>PE4 R4: a product of PE2 keeps the GL accounts of its interest, and nothing gives it a tax payable.</summary>
    [Test]
    public async Task A_product_that_was_opened_before_tax_was_withheld_is_read_with_no_tax_payable()
    {
        await InFastForward();
        var deposits = await Deposits();
        var (code, after) = (await ProductOfPe2(deposits), await Product(Savings(deposits)));

        var read = await Read(code);

        Assert.That((read.Product.InterestGlAccounts, read.Product.TaxPayable), Is.EqualTo((Interest(), (GlAccountNumber?)null)));
        Assert.That(await RatesOn(code, First), Is.EqualTo(new ReadRatesOutcome.Found(
            new ProductRates(code, Nzd, new InterestOnDate(Actual365, YearPart.Of(1, 365), RateSetNumber.First, First, OneTier, Interest(), null)))));
        Assert.That((await Read(after)).Product.TaxPayable, Is.EqualTo(Tax()), "one that is opened now names one");
        Assert.That(await OpenProduct(code, Savings(deposits)), Is.InstanceOf<OpenProductOutcome.OpenOtherwise>()
            .With.Property(nameof(OpenProductOutcome.OpenOtherwise.Content)).Property(nameof(ProductContent.TaxPayable)).Null);
    }

    /// <summary>PE5 R4: nothing gives a product that was opened with no dormancy period one.</summary>
    [Test]
    public async Task A_product_that_was_opened_before_there_was_a_dormancy_period_is_read_with_none()
    {
        await InFastForward();
        var deposits = await Deposits();
        var (code, after) = (await ProductOfPe2(deposits), await Product(Savings(deposits, period: DormancyPeriod.Of(365))));

        Assert.That((await Read(code)).Product.DormancyPeriod, Is.Null);
        Assert.That((await Read(after)).Product.DormancyPeriod, Is.EqualTo(DormancyPeriod.Of(365)));
        Assert.That(
            (await Products.Read(CancellationToken.None)).ToDictionary(product => product.Code, product => product.DormancyPeriod),
            Is.EquivalentTo(new Dictionary<ProductCode, DormancyPeriod?> { [code] = null, [after] = DormancyPeriod.Of(365) }));
        Assert.That(await OpenProduct(code, Savings(deposits, period: DormancyPeriod.Of(365))), Is.InstanceOf<OpenProductOutcome.OpenOtherwise>()
            .With.Property(nameof(OpenProductOutcome.OpenOtherwise.Content)).Property(nameof(ProductContent.DormancyPeriod)).Null);
    }

    [Test]
    public async Task The_tiers_are_read_in_the_order_of_their_places()
    {
        await OnTheSharedDatabase();

        var read = await Read(await Product(Savings(await Deposits(), ThreeTiers)));

        Assert.That(read.RateSets.Single().Tiers, Is.EqualTo(ThreeTiers));
    }

    [Test]
    public async Task A_code_that_no_product_has_is_unknown()
    {
        await OnTheSharedDatabase();

        Assert.That(await Products.Read(NewCode(), CancellationToken.None), Is.Null);
    }

    [Test]
    public async Task Every_product_is_read_in_the_order_of_the_codes_with_what_its_opening_wrote()
    {
        await OnTheSharedDatabase();
        var deposits = await Deposits();
        var mine = new[] { await Product(Savings(deposits)), await Product(Plain(deposits)), await Product(Savings(deposits, ThreeTiers)) };

        var read = await Products.Read(CancellationToken.None);

        Assert.That(read.Select(product => product.Code.Value), Is.Ordered.Using((IComparer<string>)StringComparer.Ordinal));
        var expected = new List<Product>();
        foreach (var code in mine.OrderBy(code => code.Value, StringComparer.Ordinal))
        {
            expected.Add((await Read(code)).Product);
        }

        Assert.That(read.Where(product => mine.Contains(product.Code)), Is.EqualTo(expected));
    }

    [Test]
    public async Task The_codes_are_in_the_order_of_the_binary_collation()
    {
        await InFastForward();
        var deposits = await Deposits();
        foreach (var code in new[] { "B", "A1", "A-1", "AB", "1" })
        {
            await OpenProduct(ProductCode.Of(code), Plain(deposits));
        }

        Assert.That((await Products.Read(CancellationToken.None)).Select(product => product.Code.Value), Is.EqualTo(new[] { "1", "A-1", "A1", "AB", "B" }));
    }

    [Test]
    public async Task A_core_with_no_product_has_an_empty_list()
    {
        await InFastForward();

        Assert.That(await Products.Read(CancellationToken.None), Is.Empty);
    }

    [Test]
    public async Task Both_reads_are_answered_while_the_core_is_not_taking_business()
    {
        await InFastForward();
        var code = await Product(Savings(await Deposits()));
        var (one, all) = (await Read(code), await Products.Read(CancellationToken.None));
        await StartAlone();

        Assert.That((await Read(code)).Product, Is.EqualTo(one.Product));
        Assert.That((await Read(code)).RateSets, Is.EqualTo(one.RateSets));
        Assert.That(await Products.Read(CancellationToken.None), Is.EqualTo(all));
        Assert.That(all, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task In_a_picture_of_its_caller_the_list_is_of_the_moment_of_the_first_read()
    {
        await InFastForward();
        var deposits = await Deposits();
        await Product(Savings(deposits));

        var (before, after) = await Transactions().Picture(
            async (picture, token) =>
            {
                var first = await Products.Read(picture, token);
                await Product(Savings(deposits));
                return (first, await Products.Read(picture, token));
            },
            CancellationToken.None);

        Assert.That(before, Has.Count.EqualTo(1));
        Assert.That(after, Is.EqualTo(before));
        Assert.That(await Products.Read(CancellationToken.None), Has.Count.EqualTo(2));
    }
}
