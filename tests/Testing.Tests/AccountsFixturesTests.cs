using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;

namespace MyBank.Testing.Tests;

/// <summary>CL2 R18: the request ids, the customers and the accounts that Testing gives a test.</summary>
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

        Assert.That((account?.Content.Currency, account?.OpenedBy), Is.EqualTo((Usd, "test-fixture")));
        var under = (await new ChartReading(LedgerStore.Contexts(shared.Core)).Read(account!.Content.GlAccount, CancellationToken.None))?.Content;
        Assert.That((under?.Type, under?.Currency, under?.HasSubledger), Is.EqualTo((GlAccountType.Liability, Usd, true)));
        Assert.That((await Customer(shared, account.Content.Customer))?.Accounts.Select(its => its.Number), Is.EqualTo(new[] { account.Number }));
    }

    [Test]
    public async Task An_account_that_it_opens_is_of_the_customer_and_under_the_GL_account_that_the_test_gives()
    {
        var shared = await TestRun.SharedDatabase();
        var (customer, deposits) = (await shared.OpenCustomer(), await shared.OpenGlAccount(GlAccountType.Liability, Nzd, hasSubledger: true));

        var account = await Account(shared, await shared.OpenAccount(Nzd, customer, deposits));

        Assert.That(account?.Content, Is.EqualTo(new AccountContent(customer, Nzd, deposits)));
    }

    [Test]
    public async Task On_a_core_with_no_business_date_it_is_a_fault_of_the_test()
    {
        await using var fresh = await TestRun.FreshDatabase();

        Assert.That(() => fresh.OpenCustomer(), Throws.InvalidOperationException);
        Assert.That(() => fresh.OpenAccount(Nzd), Throws.InvalidOperationException);
        Assert.That(() => fresh.OpenAccount(Nzd, CustomerNumber.Of("C100001"), GlAccountNumber.Of("2010-NZD")), Throws.InvalidOperationException);
    }

    private static Task<Customer?> Customer(TestDatabase database, CustomerNumber number) =>
        new CustomerReading(AccountsStore.Contexts(database.Core)).Read(number, CancellationToken.None);

    private static Task<Account?> Account(TestDatabase database, AccountNumber number) =>
        new AccountReading(AccountsStore.Contexts(database.Core)).Read(number, CancellationToken.None);
}
