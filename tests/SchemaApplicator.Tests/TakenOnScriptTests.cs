using MyBank.SchemaApplicator.Tests.Support;
using MyBank.Testing;

namespace MyBank.SchemaApplicator.Tests;

/// <summary>MG3 R1 and R2: what the database keeps of what the core took on, whatever the code does. The rows are written by hand, as the module login.</summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class TakenOnScriptTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const string At = "'2026-12-06T02:00:00+00:00'";

    private TestDatabase? _made;

    private TestDatabase Database => _made ?? throw new InvalidOperationException("The test made no database.");

    [TearDown]
    public async Task LetTheDatabaseGo()
    {
        if (_made is not null)
        {
            await _made.DisposeAsync();
        }
    }

    [Test]
    public async Task The_two_scripts_come_after_that_of_the_date_since_which_an_account_is_unused() =>
        Assert.That(
            await Sql.Rows((await TestRun.SharedDatabase()).Owner, "SELECT Number, Name FROM dbo.SchemaJournal WHERE Number BETWEEN 30 AND 32 ORDER BY Number"),
            Is.EqualTo(new[] { "30 | 0030_account_unused_since.sql", "31 | 0031_taken_on.sql", "32 | 0032_opening_accrued_interest.sql" }));

    [Test]
    public async Task A_customer_and_an_account_have_one_take_on_record_each_which_nothing_changes()
    {
        await ACustomerAndAnAccount();

        Assert.That(await ErrorOf(OfTheCustomer()), Is.Null);
        Assert.That(await ErrorOf(OfTheAccount()), Is.Null);

        Assert.That(await Sql.Rows(Database.Core, "SELECT CustomerNumber, BatchNumber FROM core.CustomerTakenOn"), Is.EqualTo(new[] { "C000001 | 1" }));
        Assert.That(
            await Sql.Rows(Database.Core, "SELECT BatchNumber, CONCAT(AsAt, ' ', OpenedOn, ' ', FirstOpenedOn, ' ', UnusedSince) FROM core.AccountTakenOn"),
            Is.EqualTo(new[] { "1 | 2026-12-05 2026-12-06 2025-03-22 2025-09-09" }));
        Assert.That(await ErrorOf(OfTheCustomer(batch: 2)), Is.EqualTo(KeyBroken), "a second record of the customer");
        Assert.That(await ErrorOf(OfTheAccount(batch: 2)), Is.EqualTo(KeyBroken), "a second record of the account");
        foreach (var table in new[] { "CustomerTakenOn", "AccountTakenOn" })
        {
            Assert.That(await ErrorOf($"UPDATE core.{table} SET BatchNumber = 2"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf($"DELETE FROM core.{table}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task The_days_that_an_account_brings_may_be_the_day_as_at_and_may_lie_before_the_first_business_date([Values("2026-12-05", "1999-12-31")] string day)
    {
        await ACustomerAndAnAccount();

        Assert.That(await ErrorOf(OfTheAccount(firstOpenedOn: day, unusedSince: day)), Is.Null);
    }

    [Test]
    public async Task What_a_take_on_record_does_not_take()
    {
        await ACustomerAndAnAccount();

        await IsRefused(OfTheCustomer(customer: "C000002"), "a customer that is not there");
        await IsRefused(OfTheCustomer(batch: 0), "a customer of the batch 0");
        await IsRefused(OfTheCustomer(batch: 1_000_000), "a customer of the batch 1,000,000");
        await IsRefused(OfTheAccount(account: "99"), "an account that is not there");
        await IsRefused(OfTheAccount(batch: 0), "an account of the batch 0");
        await IsRefused(OfTheAccount(batch: 1_000_000), "an account of the batch 1,000,000");
        await IsRefused(OfTheAccount(asAt: "2026-12-06"), "an account as at its opening date");
        await IsRefused(OfTheAccount(asAt: "2026-12-04"), "an account as at two days before its opening date");
        await IsRefused(OfTheAccount(firstOpenedOn: "2026-12-06"), "an account that was first opened after the day as at");
        await IsRefused(OfTheAccount(unusedSince: "2026-12-06"), "an account that is unused since a day after the day as at");
    }

    [Test]
    public async Task An_account_that_was_taken_on_has_one_opening_accrued_interest_which_nothing_changes()
    {
        await ACustomerAndAnAccount();
        await Sql.Execute(Database.Core, OfTheAccount());

        Assert.That(await ErrorOf(OfTheInterest()), Is.Null);

        Assert.That(
            await Sql.Rows(Database.Core, "SELECT Currency, Amount, CONCAT(AsAt, N'') FROM core.OpeningAccruedInterest"), Is.EqualTo(new[] { "NZD | 13.16000000 | 2026-12-05" }));
        Assert.That(await ErrorOf(OfTheInterest(amount: "0")), Is.EqualTo(KeyBroken), "a second one of the account");
        Assert.That(await ErrorOf("UPDATE core.OpeningAccruedInterest SET Amount = 0"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf("DELETE FROM core.OpeningAccruedInterest"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task What_an_opening_accrued_interest_does_not_take()
    {
        await ACustomerAndAnAccount();
        await IsRefused(OfTheInterest(), "that of an account with no take-on record");
        await Sql.Execute(Database.Core, OfTheAccount());

        await IsRefused(OfTheInterest(amount: "-0.00000001"), "one below zero");
        await IsRefused(OfTheInterest(asAt: "2026-12-04"), "one as at another day than the take-on record");
        await IsRefused(OfTheInterest(currency: "USD"), "one in another currency than the account");
        Assert.That(await ErrorOf(OfTheInterest(amount: "0")), Is.Null, "one of zero");
    }

    /// <summary>A customer and an account of it, both opened on 2026-12-06.</summary>
    private async Task ACustomerAndAnAccount()
    {
        _made = await TestRun.FreshDatabase();
        const string opened = $"'2026-12-06', N'load', {At}";
        foreach (var statement in new[]
        {
            $"INSERT INTO core.LedgerCurrency (Currency, KeptOn, KeptBy, KeptAt) VALUES ('NZD', {opened})",
            "INSERT INTO core.GlAccount (GlAccountNumber, Name, GlAccountType, Currency, HasSubledger, OpenedOn, OpenedBy, OpenedAt) " +
            $"VALUES (N'2010-NZD', N'Customer deposits', N'liability', 'NZD', 1, {opened})",
            $"INSERT INTO core.Customer (CustomerNumber, CustomerKind, Name, OpenedOn, OpenedBy, OpenedAt, RequestId) VALUES (N'C000001', N'person', N'Aroha Ngata', {opened}, N'c')",
            "INSERT INTO core.Account (AccountNumber, CustomerNumber, Currency, GlAccountNumber, HasSubledger, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
            $"VALUES (N'A-1', N'C000001', 'NZD', N'2010-NZD', 1, {opened}, N'a')",
        })
        {
            await Sql.Execute(Database.Core, statement);
        }
    }

    private Task<int?> ErrorOf(string statement) => Sql.ErrorOf(Database.Core, statement);

    private async Task IsRefused(string statement, string what) => Assert.That(await ErrorOf(statement), Is.EqualTo(ConstraintBroken), what);

    private static string OfTheCustomer(string customer = "C000001", int batch = 1) =>
        $"INSERT INTO core.CustomerTakenOn (CustomerNumber, BatchNumber) VALUES (N'{customer}', {batch})";

    private const string TheAccount = "(SELECT AccountId FROM core.Account WHERE AccountNumber = N'A-1')";

    private static string OfTheInterest(string currency = "NZD", string amount = "13.16", string asAt = "2026-12-05") =>
        $"INSERT INTO core.OpeningAccruedInterest (AccountId, Currency, Amount, AsAt) VALUES ({TheAccount}, '{currency}', {amount}, '{asAt}')";

    private static string OfTheAccount(
        string account = TheAccount,
        int batch = 1,
        string asAt = "2026-12-05",
        string firstOpenedOn = "2025-03-22",
        string unusedSince = "2025-09-09") =>
        $"INSERT INTO core.AccountTakenOn (AccountId, BatchNumber, AsAt, FirstOpenedOn, UnusedSince) VALUES ({account}, {batch}, '{asAt}', '{firstOpenedOn}', '{unusedSince}')";
}
