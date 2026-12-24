using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>CL3 R27: the ledger currencies, the GL accounts and the posting references that Testing gives a test.</summary>
public sealed class LedgerFixturesTests
{
    private const string Currencies = "SELECT STRING_AGG(CONCAT(Currency, ' ', KeptOn, ' ', KeptBy), ', ') WITHIN GROUP (ORDER BY Currency) FROM core.LedgerCurrency";

    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly FirstBusinessDate First = new(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward);

    [Test]
    public async Task The_shared_test_database_has_every_currency_as_a_ledger_currency()
    {
        var shared = await TestRun.SharedDatabase();
        var again = await TestRun.SharedDatabase();

        Assert.That(
            await Sql.Scalar(shared.Core, Currencies),
            Is.EqualTo("JPY 2030-01-01 test-fixture, KWD 2030-01-01 test-fixture, NZD 2030-01-01 test-fixture, USD 2030-01-01 test-fixture"));
        Assert.That(again, Is.SameAs(shared));
    }

    [Test]
    public async Task A_fresh_test_database_has_the_ledger_currencies_that_the_test_asks_for_and_no_other()
    {
        await using var without = await TestRun.FreshDatabase(first: First);
        await using var with = await TestRun.FreshDatabase(first: First, currencies: [Nzd]);

        Assert.That(await Sql.Scalar(without.Core, Currencies), Is.Null);
        Assert.That(await Sql.Scalar(with.Core, Currencies), Is.EqualTo("NZD 2027-03-01 test-fixture"));
    }

    [Test]
    public void A_ledger_currency_with_no_first_business_date_is_a_fault_of_the_test() =>
        Assert.That(() => TestRun.FreshDatabase(currencies: [Nzd]), Throws.ArgumentException);

    [Test]
    public async Task Two_GL_accounts_that_it_opens_have_two_numbers()
    {
        var shared = await TestRun.SharedDatabase();

        var asset = await shared.OpenGlAccount(GlAccountType.Asset, Nzd);
        var liability = await shared.OpenGlAccount(GlAccountType.Liability, Currency.FromCode("USD"), hasSubledger: true);

        Assert.That(asset, Is.Not.EqualTo(liability));
        Assert.That(await Row(shared, asset), Is.EqualTo("asset NZD 0 test-fixture"));
        Assert.That(await Row(shared, liability), Is.EqualTo("liability USD 1 test-fixture"));
    }

    [Test]
    public async Task A_GL_account_that_the_ledger_does_not_open_is_a_fault_of_the_test()
    {
        await using var fresh = await TestRun.FreshDatabase(first: First);

        Assert.That(() => fresh.OpenGlAccount(GlAccountType.Asset, Nzd), Throws.InvalidOperationException);
    }

    [Test]
    public void Two_posting_references_that_it_makes_differ()
    {
        var first = LedgerFixtures.PostingReference();

        Assert.That(LedgerFixtures.PostingReference(), Is.Not.EqualTo(first));
    }

    private static Task<object?> Row(TestDatabase database, GlAccountNumber number) =>
        Sql.Scalar(database.Core, $"SELECT CONCAT(GlAccountType, ' ', Currency, ' ', HasSubledger, ' ', OpenedBy) FROM core.GlAccount WHERE GlAccountNumber = N'{number}'");
}
