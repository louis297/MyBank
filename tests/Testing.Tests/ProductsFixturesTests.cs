using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;

namespace MyBank.Testing.Tests;

/// <summary>PE1 R23 and PE5 R20: the product codes, the products and the day counts that Testing gives a test.</summary>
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
        Assert.That((read?.Product.InterestGlAccounts, read?.Product.TaxPayable), Is.EqualTo(((InterestGlAccounts?)null, (GlAccountNumber?)null)));
        Assert.That(await Content(shared, read!.Product.GlAccount), Is.EqualTo((GlAccountType.Liability, Usd, true)));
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
        var interest = read?.Product.InterestGlAccounts;
        Assert.That(interest, Is.Not.Null, "it names two GL accounts of interest");
        Assert.That(await Content(shared, interest!.Expense), Is.EqualTo((GlAccountType.Expense, Nzd, false)));
        Assert.That(await Content(shared, interest.Payable), Is.EqualTo((GlAccountType.Liability, Nzd, false)));
        var tax = read?.Product.TaxPayable;
        Assert.That(tax, Is.Not.Null.And.Not.EqualTo(interest.Payable), "it names a tax payable too");
        Assert.That(await Content(shared, tax!), Is.EqualTo((GlAccountType.Liability, Nzd, false)));
    }

    [Test]
    public async Task A_product_that_it_opens_names_the_GL_accounts_of_interest_and_of_tax_that_the_test_gives()
    {
        var shared = await TestRun.SharedDatabase();
        var (interest, tax) = (await shared.OpenInterestGlAccounts(Nzd), await shared.OpenTaxPayable(Nzd));

        var read = await Read(
            shared, await shared.OpenProduct(Nzd, null, Actual365, Tiers.Of(Tier.Of(Money.Zero(Nzd), AnnualRate.Of(3.65m))), interestGlAccounts: interest, taxPayable: tax));

        Assert.That((read?.Product.InterestGlAccounts, read?.Product.TaxPayable), Is.EqualTo((interest, tax)));
    }

    [Test]
    public async Task A_product_that_it_opens_sets_no_dormancy_period_unless_the_test_gives_one()
    {
        var shared = await TestRun.SharedDatabase();

        Assert.That((await Read(shared, await shared.OpenProduct(Nzd)))?.Product.DormancyPeriod, Is.Null);
        Assert.That((await Read(shared, await shared.OpenProduct(Nzd, dormancyPeriod: DormancyPeriod.Of(3))))?.Product.DormancyPeriod, Is.EqualTo(DormancyPeriod.Of(3)));
    }

    /// <summary>PE5 R20: the fixture closes a date with the steps of the hosts, the dormancy step among them.</summary>
    [Test]
    public async Task An_account_under_a_product_with_a_period_of_3_is_dormant_once_four_dates_have_closed_and_one_under_none_is_not()
    {
        await using var fresh = await TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward), currencies: [Nzd]);
        var quiet = await fresh.OpenAccount(await fresh.OpenProduct(Nzd, dormancyPeriod: DormancyPeriod.Of(3)));
        var without = await fresh.OpenAccount(await fresh.OpenProduct(Nzd));

        await fresh.MoveTheBusinessDateOn(3);
        Assert.That((await StateOf(fresh, quiet), await StateOf(fresh, without)), Is.EqualTo((AccountState.Open, AccountState.Open)));
        await fresh.MoveTheBusinessDateOn(1);

        Assert.That((await StateOf(fresh, quiet), await StateOf(fresh, without)), Is.EqualTo((AccountState.Dormant, AccountState.Open)));
        Assert.That(await SubledgerBooks.Problems(fresh), Is.Empty);
        Assert.That(await EodRuns.Problems(fresh), Is.Empty);
    }

    [Test]
    public async Task On_a_core_with_no_business_date_it_is_a_fault_of_the_test()
    {
        await using var fresh = await TestRun.FreshDatabase();

        Assert.That(() => fresh.OpenProduct(Nzd), Throws.InvalidOperationException);
        Assert.That(() => fresh.OpenProduct(Nzd, GlAccountNumber.Of("2010-NZD")), Throws.InvalidOperationException);
    }

    private static async Task<AccountState?> StateOf(TestDatabase database, AccountNumber account) =>
        (await new AccountReading(AccountsStore.Contexts(database.Core)).Read(account, CancellationToken.None))?.Balance.State;

    private static async Task<(GlAccountType Type, Currency Currency, bool HasSubledger)?> Content(TestDatabase database, GlAccountNumber number) =>
        (await new ChartReading(LedgerStore.Contexts(database.Core)).Read(number, CancellationToken.None))?.Content is { } its ? (its.Type, its.Currency, its.HasSubledger) : null;

    private static Task<ProductWithRates?> Read(TestDatabase database, ProductCode code) => new ProductReading(ProductsStore.Contexts(database.Core)).Read(code, CancellationToken.None);
}
