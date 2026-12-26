using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Postings;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Reads;
using MyBank.Core.Products.Store;
using MyBank.Primitives;

namespace MyBank.Testing.Tests;

/// <summary>CL2 R18 and PE1 R23: the request ids, the customers and the accounts that Testing gives a test.</summary>
public sealed class AccountsFixturesTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");

    [Test]
    public void Two_request_ids_that_it_makes_differ()
    {
        var first = AccountsFixtures.RequestId();

        Assert.That(AccountsFixtures.RequestId(), Is.Not.EqualTo(first));
    }

    [Test]
    public async Task A_customer_that_it_opens_is_read_under_the_name_of_the_fixture()
    {
        var shared = await TestRun.SharedDatabase();
        var organisation = new CustomerContent(CustomerKind.Organisation, CustomerName.Of("Kauri Timber Limited"));

        var (first, second) = (await shared.OpenCustomer(), await shared.OpenCustomer(organisation));

        Assert.That(first, Is.Not.EqualTo(second));
        Assert.That((await Customer(shared, first))?.OpenedBy, Is.EqualTo("test-fixture"));
        Assert.That((await Customer(shared, second))?.Content, Is.EqualTo(organisation));
    }

    [Test]
    public async Task An_account_that_it_opens_stands_under_a_liability_with_a_subledger_in_its_currency()
    {
        var shared = await TestRun.SharedDatabase();

        var account = await Account(shared, await shared.OpenAccount(Usd));

        Assert.That((account?.Currency, account?.OpenedBy), Is.EqualTo((Usd, "test-fixture")));
        var under = (await new ChartReading(LedgerStore.Contexts(shared.Core)).Read(account!.GlAccount, CancellationToken.None))?.Content;
        Assert.That((under?.Type, under?.Currency, under?.HasSubledger), Is.EqualTo((GlAccountType.Liability, Usd, true)));
        Assert.That((await Customer(shared, account.Customer))?.Accounts.Select(its => its.Number), Is.EqualTo(new[] { account.Number }));
    }

    [Test]
    public async Task An_account_that_it_opens_is_of_the_customer_and_under_the_GL_account_that_the_test_gives()
    {
        var shared = await TestRun.SharedDatabase();
        var (customer, deposits) = (await shared.OpenCustomer(), await shared.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));

        var account = await Account(shared, await shared.OpenAccount(Nzd, customer, deposits));

        Assert.That((account?.Customer, account?.Currency, account?.GlAccount), Is.EqualTo((customer, Nzd, deposits)));
        Assert.That(await PaysInterest(shared, account!), Is.False, "the product that the fixture opened for it pays none");
    }

    /// <summary>PE1 R23.</summary>
    [Test]
    public async Task An_account_that_it_opens_runs_under_the_product_that_the_test_gives()
    {
        var shared = await TestRun.SharedDatabase();
        var tiers = Tiers.Of(Tier.Of(Money.Zero(Usd), AnnualRate.Of(1.825m)));
        var savings = await shared.OpenProduct(Usd, dayCount: DayCountWord.Of("actual365"), tiers: tiers);

        var account = await Account(shared, await shared.OpenAccount(savings));

        Assert.That((account?.Product, account?.Currency), Is.EqualTo((savings, Usd)));
        Assert.That(await PaysInterest(shared, account!), Is.True);
    }

    /// <summary>CL7 R23.</summary>
    [TestCase("NZD", "100.00")]
    [TestCase("USD", "250.00")]
    public async Task An_account_that_it_gives_money_was_credited_with_it_by_the_fixture(string code, string amount)
    {
        var shared = await TestRun.SharedDatabase();
        var currency = Currency.FromCode(code);
        Assert.That(Money.TryRead(amount, currency, out var money), Is.True);
        var (customer, deposits, cash) = (
            await shared.OpenCustomer(), await shared.OpenGlAccount(GlAccountType.Liability, currency, hasSubledger: true), await shared.OpenGlAccount(GlAccountType.Asset, currency));

        var account = await Account(shared, await shared.OpenAccountWith(money!, customer, deposits, cash));

        Assert.That((account?.Customer, account?.Currency, account?.GlAccount), Is.EqualTo((customer, currency, deposits)));
        Assert.That(await PaysInterest(shared, account!), Is.False);
        Assert.That(account?.Balance, Is.EqualTo(AccountBalance.Of(money!, 1, FirstBusinessDate.Shared.Date)));
        var posting = await OnlyPosting(shared, account!);
        Assert.That(posting.AskedBy, Is.EqualTo("test-fixture"));
        Assert.That(posting.Lines, Is.EqualTo(new[]
        {
            PostingLine.Of(cash, Side.Debit, money!), PostingLine.Of(deposits, Side.Credit, money!, account!.Id, LineNumber.Of(1)),
        }));
    }

    [Test]
    public async Task The_money_of_an_account_comes_from_an_asset_of_the_fixtures_own_unless_the_test_gives_one()
    {
        var shared = await TestRun.SharedDatabase();

        var account = await Account(shared, await shared.OpenAccountWith(Money.Of(100m, Nzd)));

        Assert.That(account?.Balance, Is.EqualTo(AccountBalance.Of(Money.Of(100m, Nzd), 1, FirstBusinessDate.Shared.Date)));
        var from = (await OnlyPosting(shared, account!)).Lines[0].GlAccount;
        var content = (await new ChartReading(LedgerStore.Contexts(shared.Core)).Read(from, CancellationToken.None))?.Content;
        Assert.That((content?.Type, content?.Currency, content?.HasSubledger), Is.EqualTo((GlAccountType.Asset, Nzd, false)));
    }

    [Test]
    public async Task On_a_core_with_no_business_date_it_is_a_fault_of_the_test()
    {
        await using var fresh = await TestRun.FreshDatabase();

        Assert.That(() => fresh.OpenCustomer(), Throws.InvalidOperationException);
        Assert.That(() => fresh.OpenAccount(Nzd), Throws.InvalidOperationException);
        Assert.That(() => fresh.OpenAccountWith(Money.Of(100m, Nzd)), Throws.InvalidOperationException);
        Assert.That(() => fresh.OpenAccount(Nzd, CustomerNumber.Of("C100001"), GlAccountNumber.Of("2010-NZD")), Throws.InvalidOperationException);
    }

    /// <summary>Whether the product of the account pays interest.</summary>
    private static async Task<bool?> PaysInterest(TestDatabase database, Account account) =>
        (await new ProductReading(ProductsStore.Contexts(database.Core)).Read(account.Product!, CancellationToken.None))?.Product.PaysInterest;

    /// <summary>The posting of the one line that names the account.</summary>
    private static async Task<Posting> OnlyPosting(TestDatabase database, Account account)
    {
        var lines = await LedgerStore.Transactions(database.Core).Picture(
            (transaction, token) => new AccountLines().Read(transaction, account.Id, after: 0, atMost: 2, token), CancellationToken.None);
        Assert.That(lines, Has.Count.EqualTo(1));
        return (await new PostingReading(LedgerStore.Contexts(database.Core)).Read(lines[0].PostingId, CancellationToken.None))!;
    }

    private static Task<Customer?> Customer(TestDatabase database, CustomerNumber number) =>
        new CustomerReading(AccountsStore.Contexts(database.Core)).Read(number, CancellationToken.None);

    private static Task<Account?> Account(TestDatabase database, AccountNumber number) =>
        new AccountReading(AccountsStore.Contexts(database.Core)).Read(number, CancellationToken.None);
}
