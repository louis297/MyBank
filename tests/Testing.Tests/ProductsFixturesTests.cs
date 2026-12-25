using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;

namespace MyBank.Testing.Tests;

/// <summary>PE1 R23: the product codes, the products and the day counts that Testing gives a test.</summary>
public sealed class ProductsFixturesTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly DayCountWord Actual365 = DayCountWord.Of("actual365");

    [Test]
    public void Two_product_codes_that_it_makes_differ()
    {
        var first = ProductsFixtures.ProductCode();

        Assert.That(ProductsFixtures.ProductCode(), Is.Not.EqualTo(first));
    }

    [Test]
    public void The_new_core_knows_actual_365() => Assert.That(DayCounts.OfTheNewCore.Find(Actual365), Is.InstanceOf<Actual365>());

    [Test]
    public async Task A_product_that_it_opens_pays_none_and_stands_under_a_liability_with_a_subledger_in_its_currency()
    {
        var shared = await TestRun.SharedDatabase();

        var read = await Read(shared, await shared.OpenProduct(Usd));

        Assert.That((read?.Product.Currency, read?.Product.PaysInterest, read?.Product.DayCount, read?.Product.OpenedBy), Is.EqualTo((Usd, false, (DayCountWord?)null, "test-fixture")));
        Assert.That(read?.RateSets, Is.Empty);
        var under = (await new ChartReading(LedgerStore.Contexts(shared.Core)).Read(read!.Product.GlAccount, CancellationToken.None))?.Content;
        Assert.That((under?.Type, under?.Currency, under?.HasSubledger), Is.EqualTo((GlAccountType.Liability, Usd, true)));
    }

    [Test]
    public async Task A_product_that_it_opens_pays_interest_by_the_day_count_and_the_tiers_and_stands_under_the_GL_account_that_the_test_gives()
    {
        var shared = await TestRun.SharedDatabase();
        var deposits = await shared.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true);
        var tiers = Tiers.Of(Tier.Of(Money.Zero(Nzd), AnnualRate.Of(1.825m)), Tier.Of(Money.Of(10000m, Nzd), AnnualRate.Of(3.65m)));

        var read = await Read(shared, await shared.OpenProduct(Nzd, deposits, Actual365, tiers));

        Assert.That((read?.Product.GlAccount, read?.Product.PaysInterest, read?.Product.DayCount), Is.EqualTo((deposits, true, Actual365)));
        Assert.That(read?.RateSets.Single().Tiers, Is.EqualTo(tiers));
    }

    [Test]
    public async Task On_a_core_with_no_business_date_it_is_a_fault_of_the_test()
    {
        await using var fresh = await TestRun.FreshDatabase();

        Assert.That(() => fresh.OpenProduct(Nzd), Throws.InvalidOperationException);
        Assert.That(() => fresh.OpenProduct(Nzd, GlAccountNumber.Of("2010-NZD")), Throws.InvalidOperationException);
    }

    private static Task<ProductWithRates?> Read(TestDatabase database, ProductCode code) => new ProductReading(ProductsStore.Contexts(database.Core)).Read(code, CancellationToken.None);
}
