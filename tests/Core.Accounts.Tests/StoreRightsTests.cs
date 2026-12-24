using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Accounts.Tests;

/// <summary>
/// CL2 R1 to R4 and CL7 R2 to R4: what the database keeps of customers, accounts and balance rows, whatever the code does. Each test is
/// connected as the module login and writes its rows itself, in a database of its own.
/// </summary>
public sealed class StoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const string At = "'2027-03-01T02:00:00+00:00'";

    private static readonly Currency Nzd = Currency.FromCode("NZD");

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
    public async Task The_series_are_two_with_the_count_zero_and_a_count_is_moved_on()
    {
        _made = await TestRun.FreshDatabase();

        Assert.That(await Series(), Is.EqualTo("account 0, customer 0"));

        await using (var context = AccountsStore.Contexts(Database.Core).Create())
        {
            var customer = await context.NumberSeries.SingleAsync(row => row.Series == NumberSeries.Customer);
            customer.Taken = 1;
            await context.SaveChangesAsync();
        }

        Assert.That(await Series(), Is.EqualTo("account 0, customer 1"));
    }

    [Test]
    public async Task The_model_writes_a_customer_and_an_account_and_reads_them_back()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        var date = BusinessDate.Of(2027, 3, 1);
        var at = new DateTimeOffset(2027, 3, 1, 2, 0, 0, TimeSpan.Zero);
        long accountId;
        await using (var context = AccountsStore.Contexts(Database.Core).Create())
        {
            context.Add(new CustomerRecord
            {
                CustomerNumber = "C100001", CustomerKind = CustomerKind.Organisation, Name = "Kauri Timber Limited", OpenedOn = date, OpenedBy = "local", OpenedAt = at,
                RequestId = "customer-1",
            });
            await context.SaveChangesAsync();
            var account = new AccountRecord
            {
                AccountNumber = "99-0001-0500007-000", CustomerNumber = "C100001", Currency = Nzd, GlAccountNumber = "2010-NZD", OpenedOn = date, OpenedBy = "local", OpenedAt = at,
                RequestId = "account-1",
            };
            context.Add(account);
            await context.SaveChangesAsync();
            accountId = account.AccountId;
        }

        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(CustomerNumber, ' ', CustomerKind, ' ', OpenedOn, ' ', OpenedBy, ' ', RequestId) FROM core.Customer"),
            Is.EqualTo("C100001 organisation 2027-03-01 local customer-1"));
        Assert.That(
            await Scalar(
                Database.Core,
                "SELECT CONCAT(AccountNumber, ' ', CustomerNumber, ' ', Currency, ' ', GlAccountNumber, ' ', HasSubledger, ' ', OpenedOn, ' ', OpenedBy, ' ', RequestId) FROM core.Account"),
            Is.EqualTo("99-0001-0500007-000 C100001 NZD 2010-NZD 1 2027-03-01 local account-1"));

        await using var again = AccountsStore.Contexts(Database.Core).Create();
        var customer = await again.Customers.SingleAsync(row => row.CustomerKind == CustomerKind.Organisation);
        var read = await again.Accounts.SingleAsync();
        Assert.That((customer.CustomerNumber, customer.Name, customer.OpenedOn, customer.OpenedAt), Is.EqualTo(("C100001", "Kauri Timber Limited", date, at)));
        Assert.That((read.AccountId, read.Currency, read.HasSubledger, read.OpenedAt), Is.EqualTo((accountId, Nzd, true, at)));
        Assert.That(accountId, Is.GreaterThanOrEqualTo(1));
    }

    [Test]
    public async Task Nothing_of_a_customer_and_of_an_account_is_ever_changed_or_removed()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        await Succeeds(Customer("C100001"));
        await Succeeds(Account("A-1"));

        foreach (var (table, column) in new[] { ("Customer", "Name"), ("Account", "OpenedBy") })
        {
            Assert.That(await ErrorOf(Database.Core, $"UPDATE core.{table} SET {column} = {column}"), Is.EqualTo(PermissionDenied), $"update {table}");
        }

        foreach (var table in new[] { "Account", "Customer" })
        {
            Assert.That(await ErrorOf(Database.Core, $"DELETE FROM core.{table}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }
    }

    [Test]
    public async Task No_series_is_added_or_removed()
    {
        _made = await TestRun.FreshDatabase();

        Assert.That(await ErrorOf(Database.Core, "INSERT INTO core.NumberSeries (Series, Taken) VALUES (N'other', 0)"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf(Database.Core, "DELETE FROM core.NumberSeries"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task What_a_series_does_not_take()
    {
        _made = await TestRun.FreshDatabase();

        await IsRefused("UPDATE core.NumberSeries SET Taken = -1 WHERE Series = N'customer'", ConstraintBroken, "a count below zero");
        await IsRefused("UPDATE core.NumberSeries SET Series = N'other' WHERE Series = N'customer'", ConstraintBroken, "another name");
    }

    [Test]
    public async Task What_a_customer_does_not_take()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(Customer("C100001"));
        await Succeeds(Customer("C100002", kind: "organisation"));

        await IsRefused(Customer("C100001", requestId: "another"), KeyBroken, "a second customer with one customer number");
        await IsRefused(Customer("C100003", requestId: "request-C100001"), KeyBroken, "a second customer with one request id");
        await IsRefused(Customer("C100003", kind: "Person"), ConstraintBroken, "a kind in other letters");
        await IsRefused(Customer("C100003", name: string.Empty), ConstraintBroken, "an empty name");
        await IsRefused(Customer("C100003", openedBy: string.Empty), ConstraintBroken, "a customer that nobody opened");
    }

    [Test]
    public async Task What_an_account_does_not_take()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        await Succeeds(Customer("C100001"));
        await Succeeds(Account("A-1"));
        await Succeeds(Account("A-2", currency: "USD", glAccount: "2010-USD"));

        await IsRefused(Account("A-1", requestId: "another"), KeyBroken, "a second account with one account number");
        await IsRefused(Account("A-3", requestId: "request-A-1"), KeyBroken, "a second account with one request id");
        await IsRefused(Account("A-3", customer: "C100009"), ConstraintBroken, "an account of a customer number that no customer has");
        await IsRefused(Account("A-3", currency: "USD"), ConstraintBroken, "an account in USD under deposits in NZD");
        await IsRefused(Account("A-3", glAccount: "1010-NZD"), ConstraintBroken, "an account under cash, which says that there is a subledger");
        await IsRefused(Account("A-3", glAccount: "1010-NZD", hasSubledger: false), ConstraintBroken, "an account under cash, which says that there is none");
        await IsRefused(Account("A-3", glAccount: "9999-NZD"), ConstraintBroken, "an account under a GL account that the chart does not have");
    }

    [Test]
    public async Task A_balance_row_is_written_and_moved_also_to_a_balance_below_zero()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        await Succeeds(Customer("C100001"));
        await Succeeds(Account("A-1"));
        var account = await IdOf("A-1");
        await using (var context = AccountsStore.Contexts(Database.Core).Create())
        {
            context.Add(new AccountBalanceRecord { AccountId = account, Currency = Nzd, KeptBalance = Money.Zero(Nzd), LastLineNumber = 0 });
            await context.SaveChangesAsync();
        }

        Assert.That(await BalanceRow(account), Is.EqualTo("NZD 0.0000 0"));
        foreach (var (balance, last, row) in new[] { (100m, 1, "NZD 100.0000 1"), (-5m, 2, "NZD -5.0000 2") })
        {
            await using var context = AccountsStore.Contexts(Database.Core).Create();
            var moved = await context.AccountBalances.SingleAsync(its => its.AccountId == account);
            (moved.KeptBalance, moved.LastLineNumber) = (Money.Of(balance, Nzd), last);
            await context.SaveChangesAsync();
            Assert.That(await BalanceRow(account), Is.EqualTo(row));
        }

        await using var again = AccountsStore.Contexts(Database.Core).Create();
        var read = await again.AccountBalances.SingleAsync();
        Assert.That((read.AccountId, read.KeptBalance, read.LastLineNumber), Is.EqualTo((account, Money.Of(-5m, Nzd), 2)));
    }

    [Test]
    public async Task A_balance_row_is_never_removed_and_its_account_stays_as_it_is()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        await Succeeds(Customer("C100001"));
        await Succeeds(Account("A-1"));
        await Succeeds(BalanceOf(await IdOf("A-1")));

        Assert.That(await ErrorOf(Database.Core, "DELETE FROM core.AccountBalance"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf(Database.Core, "UPDATE core.Account SET OpenedBy = OpenedBy"), Is.EqualTo(PermissionDenied));
        Assert.That(await ErrorOf(Database.Core, "DELETE FROM core.Account"), Is.EqualTo(PermissionDenied));
    }

    /// <summary>No code of the bank leaves an account without one (R8). The read says so, and not that there is no such account.</summary>
    [Test]
    public async Task An_account_with_no_balance_row_is_a_fault_for_who_reads_it()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        await Succeeds(Customer("C100001"));
        await Succeeds(Account("A-1"));

        Assert.That(
            () => new AccountReading(AccountsStore.Contexts(Database.Core)).Read(AccountNumber.Of("A-1"), CancellationToken.None),
            Throws.InvalidOperationException.With.Message.Contains("A-1"));
    }

    [Test]
    public async Task What_a_balance_row_does_not_take()
    {
        _made = await TestRun.FreshDatabase();
        await AChart();
        await Succeeds(Customer("C100001"));
        await Succeeds(Account("A-1"));
        await Succeeds(Account("A-2"));
        var (first, second) = (await IdOf("A-1"), await IdOf("A-2"));
        await Succeeds(BalanceOf(first));

        await IsRefused(BalanceOf(first), KeyBroken, "a second balance row for one account");
        await IsRefused(BalanceOf(second + 1), ConstraintBroken, "a balance row of an account id that no account has");
        await IsRefused(BalanceOf(second, currency: "USD"), ConstraintBroken, "a balance row in USD for an account in NZD");
        await IsRefused(BalanceOf(second, last: -1), ConstraintBroken, "a last line number below zero");
    }

    [TestCase("Customer")]
    [TestCase("AccountBalance")]
    public async Task Another_module_does_not_read_a_customer_or_a_balance(string table) =>
        Assert.That(await ErrorOf((await TestRun.SharedDatabase()).Channels, $"SELECT * FROM core.{table}"), Is.EqualTo(PermissionDenied));

    /// <summary>The ledger currencies NZD and USD, with deposits in each, and cash in NZD.</summary>
    private async Task AChart()
    {
        foreach (var currency in new[] { "NZD", "USD" })
        {
            await Succeeds($"INSERT INTO core.LedgerCurrency (Currency, KeptOn, KeptBy, KeptAt) VALUES ('{currency}', '2027-03-01', N'local', {At})");
            await Succeeds(GlAccount($"2010-{currency}", "liability", currency, hasSubledger: true));
        }

        await Succeeds(GlAccount("1010-NZD", "asset", "NZD", hasSubledger: false));
    }

    private Task<object?> Series() => Scalar(Database.Core, "SELECT STRING_AGG(CONCAT(Series, ' ', Taken), ', ') WITHIN GROUP (ORDER BY Series) FROM core.NumberSeries");

    private async Task<long> IdOf(string accountNumber) =>
        (long)(await Scalar(Database.Core, $"SELECT AccountId FROM core.Account WHERE AccountNumber = N'{accountNumber}'"))!;

    private Task<object?> BalanceRow(long account) =>
        Scalar(Database.Core, $"SELECT CONCAT(Currency, ' ', KeptBalance, ' ', LastLineNumber) FROM core.AccountBalance WHERE AccountId = {account}");

    private static string BalanceOf(long account, string currency = "NZD", int last = 0) =>
        $"INSERT INTO core.AccountBalance (AccountId, Currency, KeptBalance, LastLineNumber) VALUES ({account}, '{currency}', 0, {last})";

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, statement);

    private async Task IsRefused(string statement, int error, string what) => Assert.That(await ErrorOf(Database.Core, statement), Is.EqualTo(error), what);

    private static string GlAccount(string number, string type, string currency, bool hasSubledger) =>
        "INSERT INTO core.GlAccount (GlAccountNumber, Name, GlAccountType, Currency, HasSubledger, OpenedOn, OpenedBy, OpenedAt) " +
        $"VALUES (N'{number}', N'A name', N'{type}', '{currency}', {(hasSubledger ? 1 : 0)}, '2027-03-01', N'local', {At})";

    private static string Customer(string number, string kind = "person", string name = "Aroha Ngata", string openedBy = "local", string? requestId = null) =>
        "INSERT INTO core.Customer (CustomerNumber, CustomerKind, Name, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
        $"VALUES (N'{number}', N'{kind}', N'{name}', '2027-03-01', N'{openedBy}', {At}, N'{requestId ?? $"request-{number}"}')";

    private static string Account(
        string number, string customer = "C100001", string currency = "NZD", string glAccount = "2010-NZD", bool hasSubledger = true, string? requestId = null) =>
        "INSERT INTO core.Account (AccountNumber, CustomerNumber, Currency, GlAccountNumber, HasSubledger, OpenedOn, OpenedBy, OpenedAt, RequestId) " +
        $"VALUES (N'{number}', N'{customer}', '{currency}', N'{glAccount}', {(hasSubledger ? 1 : 0)}, '2027-03-01', N'local', {At}, N'{requestId ?? $"request-{number}"}')";
}
