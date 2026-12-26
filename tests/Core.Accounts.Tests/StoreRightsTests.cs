using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Reads;
using MyBank.Core.Accounts.Store;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Accounts.Tests;

/// <summary>
/// CL2 R1 to R4, CL7 R2 to R4, CL5 R1 to R4, CL6 R1 to R3 and PE1 R5: what the database keeps of customers, accounts and balance rows, of holds,
/// account freezes and changes of state, and of proof runs, whatever the code does. Each test is connected as the module login and writes its rows itself, in a
/// database of its own.
/// </summary>
public sealed class StoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const int NotNull = 515;
    private const int TooLong = 2628;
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
        await Succeeds(
            "INSERT INTO core.Product (ProductCode, Name, Currency, GlAccountNumber, HasSubledger, PaysInterest, OpenedOn, OpenedBy, OpenedAt) " +
            $"VALUES (N'CNZD', N'A name', 'NZD', N'2010-NZD', 1, 0, '2027-03-01', N'local', {At})");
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
                AccountNumber = "99-0001-0500007-000", CustomerNumber = "C100001", Currency = Nzd, GlAccountNumber = "2010-NZD", ProductCode = "CNZD", OpenedOn = date, OpenedBy = "local",
                OpenedAt = at, RequestId = "account-1",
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
                "SELECT CONCAT(AccountNumber, ' ', CustomerNumber, ' ', Currency, ' ', GlAccountNumber, ' ', HasSubledger, ' ', ProductCode, ' ', OpenedOn, ' ', OpenedBy, ' ', RequestId) FROM core.Account"),
            Is.EqualTo("99-0001-0500007-000 C100001 NZD 2010-NZD 1 CNZD 2027-03-01 local account-1"));

        await using var again = AccountsStore.Contexts(Database.Core).Create();
        var customer = await again.Customers.SingleAsync(row => row.CustomerKind == CustomerKind.Organisation);
        var read = await again.Accounts.SingleAsync(row => row.ProductCode == "CNZD");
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
            context.Add(new AccountBalanceRecord
            {
                AccountId = account, Currency = Nzd, KeptBalance = Money.Zero(Nzd), LastLineNumber = 0, AmountOnHold = Money.Zero(Nzd), AccountState = AccountState.Open,
                UnusedSince = BusinessDate.Of(2027, 3, 1),
            });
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

    /// <summary>CL5 R2: what is placed, released, lifted and changed is written once.</summary>
    [Test]
    public async Task Holds_freezes_and_changes_of_state_are_written_and_never_changed_or_removed()
    {
        _made = await TestRun.FreshDatabase();
        var account = await AnAccount("A-1");
        var date = BusinessDate.Of(2027, 3, 1);
        var at = new DateTimeOffset(2027, 3, 1, 2, 0, 0, TimeSpan.Zero);
        long hold, freeze;
        await using (var context = AccountsStore.Contexts(Database.Core).Create())
        {
            var placed = new HoldRecord
            {
                AccountId = account, Currency = Nzd, Amount = Money.Of(30m, Nzd), Reason = "Test hold", PlacedOn = date, PlacedBy = "local", PlacedAt = at, RequestId = "hold-1",
            };
            var frozen = new AccountFreezeRecord
            {
                AccountId = account, Blocks = FreezeBlocks.AllActivity, Reason = "Test freeze", PlacedOn = date, PlacedBy = "local", PlacedAt = at, RequestId = "freeze-1",
            };
            context.AddRange(placed, frozen);
            await context.SaveChangesAsync();
            (hold, freeze) = (placed.HoldId, frozen.AccountFreezeId);
            context.Add(new HoldReleaseRecord { HoldId = hold, Reason = "Test release", ReleasedOn = date, ReleasedBy = "local", ReleasedAt = at });
            context.Add(new AccountFreezeLiftRecord { AccountFreezeId = freeze, Reason = "Test lifting", LiftedOn = date, LiftedBy = "local", LiftedAt = at });
            context.Add(new AccountStateChangeRecord
            {
                AccountId = account, FromState = AccountState.Open, ToState = AccountState.Dormant, Reason = "Test change", ChangedOn = date, ChangedBy = "local", ChangedAt = at,
                RequestId = "change-1",
            });
            await context.SaveChangesAsync();
        }

        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(AccountId, ' ', Currency, ' ', Amount, ' ', PlacedOn, ' ', PlacedBy, ' ', RequestId) FROM core.Hold"),
            Is.EqualTo($"{account} NZD 30.0000 2027-03-01 local hold-1"));
        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(AccountId, ' ', Blocks, ' ', PlacedOn, ' ', PlacedBy, ' ', RequestId) FROM core.AccountFreeze"),
            Is.EqualTo($"{account} allActivity 2027-03-01 local freeze-1"));
        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(AccountId, ' ', FromState, ' ', ToState, ' ', ChangedOn, ' ', ChangedBy, ' ', RequestId) FROM core.AccountStateChange"),
            Is.EqualTo($"{account} open dormant 2027-03-01 local change-1"));
        await using (var again = AccountsStore.Contexts(Database.Core).Create())
        {
            var (read, its, change) = (await again.Holds.SingleAsync(), await again.AccountFreezes.SingleAsync(), await again.AccountStateChanges.SingleAsync());
            Assert.That((read.HoldId, read.Amount, read.Reason, read.PlacedAt), Is.EqualTo((hold, Money.Of(30m, Nzd), "Test hold", at)));
            Assert.That((its.AccountFreezeId, its.Blocks, its.Reason), Is.EqualTo((freeze, FreezeBlocks.AllActivity, "Test freeze")));
            Assert.That((change.FromState, change.ToState, change.Reason), Is.EqualTo((AccountState.Open, AccountState.Dormant, "Test change")));
            Assert.That(((await again.HoldReleases.SingleAsync()).ReleasedOn, (await again.AccountFreezeLifts.SingleAsync()).LiftedOn), Is.EqualTo((date, date)));
        }

        foreach (var table in new[] { "HoldRelease", "Hold", "AccountFreezeLift", "AccountFreeze", "AccountStateChange" })
        {
            Assert.That(await ErrorOf(Database.Core, $"UPDATE core.{table} SET Reason = Reason"), Is.EqualTo(PermissionDenied), $"update {table}");
            Assert.That(await ErrorOf(Database.Core, $"DELETE FROM core.{table}"), Is.EqualTo(PermissionDenied), $"delete {table}");
        }

        Assert.That(await ErrorOf(Database.Core, "DELETE FROM core.AccountBalance"), Is.EqualTo(PermissionDenied));
    }

    [Test]
    public async Task What_a_hold_and_its_release_do_not_take()
    {
        _made = await TestRun.FreshDatabase();
        var account = await AnAccount("A-1");
        await Succeeds(Hold(account));
        var hold = (long)(await Scalar(Database.Core, "SELECT HoldId FROM core.Hold"))!;
        await Succeeds(Release(hold));

        await IsRefused(Hold(account), KeyBroken, "a second hold under one request id");
        await IsRefused(Hold(account, requestId: "hold-2", currency: "USD"), ConstraintBroken, "a hold in USD on an account in NZD");
        await IsRefused(Hold(account, requestId: "hold-2", amount: "0.00"), ConstraintBroken, "a hold of nothing");
        await IsRefused(Hold(account + 1, requestId: "hold-2"), ConstraintBroken, "a hold of an account id that no account has");
        await IsRefused(Hold(account, requestId: "hold-2", reason: string.Empty), ConstraintBroken, "a hold with no stated reason");
        await IsRefused(Release(hold), KeyBroken, "a second release of one hold");
        await IsRefused(Release(hold + 100), ConstraintBroken, "a release of a hold id that no hold has");
    }

    [Test]
    public async Task What_a_freeze_its_lifting_and_a_change_of_state_do_not_take()
    {
        _made = await TestRun.FreshDatabase();
        var account = await AnAccount("A-1");
        await Succeeds(Freeze(account));
        var freeze = (long)(await Scalar(Database.Core, "SELECT AccountFreezeId FROM core.AccountFreeze"))!;
        await Succeeds(Lift(freeze));
        await Succeeds(Change(account, "open", "dormant"));

        await IsRefused(Freeze(account), KeyBroken, "a second account freeze under one request id");
        await IsRefused(Freeze(account, blocks: "credits", requestId: "freeze-2"), ConstraintBroken, "an account freeze that blocks credits");
        await IsRefused(Lift(freeze), KeyBroken, "a second lifting of one account freeze");
        await IsRefused(Change(account, "open", "closed"), KeyBroken, "a second change under one request id");
        await IsRefused(Change(account, "closed", "open", "change-2"), ConstraintBroken, "a change from closed");
        await IsRefused(Change(account, "open", "open", "change-2"), ConstraintBroken, "a change to the same state");
        await IsRefused(Change(account, "open", "frozen", "change-2"), ConstraintBroken, "a change to a word that is no state");
    }

    [Test]
    public async Task A_balance_row_takes_an_amount_on_hold_a_freeze_of_its_account_and_a_state()
    {
        _made = await TestRun.FreshDatabase();
        var account = await AnAccount("A-1");
        await Succeeds(Freeze(account));
        var freeze = (long)(await Scalar(Database.Core, "SELECT AccountFreezeId FROM core.AccountFreeze"))!;

        await Succeeds(Now(account, "KeptBalance = 75, LastLineNumber = 1, AmountOnHold = 30"));
        await Succeeds(Now(account, $"AccountFreezeId = {freeze}, FreezeBlocks = N'debits'"));
        await Succeeds(Now(account, "AccountState = N'dormant'"));
        await using (var context = AccountsStore.Contexts(Database.Core).Create())
        {
            var row = await context.AccountBalances.SingleAsync();
            Assert.That((row.KeptBalance, row.AmountOnHold, row.AccountState, row.AccountFreezeId, row.FreezeBlocks), Is.EqualTo((Money.Of(75m, Nzd), Money.Of(30m, Nzd), AccountState.Dormant, (long?)freeze, (FreezeBlocks?)FreezeBlocks.Debits)));
        }

        await Succeeds(Now(account, "AmountOnHold = 500"), "a reversal may leave less than what is on hold");
        await Succeeds(Now(account, "KeptBalance = 0, AmountOnHold = 0, AccountFreezeId = NULL, FreezeBlocks = NULL, AccountState = N'closed'"));
        await IsRefused(Now(account, "KeptBalance = 10"), ConstraintBroken, "money on a closed account");
        await Succeeds(Now(account, "AccountState = N'open'"), "that closed is for good is kept by code");
    }

    /// <summary>PE5 R2: a balance row has the date since which its account is unused. What the date is, the code keeps.</summary>
    [Test]
    public async Task A_balance_row_has_a_date_since_which_its_account_is_unused()
    {
        _made = await TestRun.FreshDatabase();
        var account = await AnAccount("A-1");
        await Succeeds(Account("A-2"));
        await IsRefused(BalanceOf(await IdOf("A-2"), unusedSince: "NULL"), NotNull, "a balance row with no date");

        await using (var context = AccountsStore.Contexts(Database.Core).Create())
        {
            var row = await context.AccountBalances.SingleAsync();
            Assert.That(row.UnusedSince, Is.EqualTo(BusinessDate.Of(2027, 3, 1)));
            row.UnusedSince = BusinessDate.Of(2027, 11, 9);
            await context.SaveChangesAsync();
        }

        Assert.That(await Scalar(Database.Core, "SELECT CONVERT(nvarchar(10), UnusedSince, 23) FROM core.AccountBalance"), Is.EqualTo("2027-11-09"));
        await Succeeds(Now(account, "UnusedSince = '2027-02-28'"), "that it is not before the opening is kept by code");
        await IsRefused(Now(account, "UnusedSince = NULL"), NotNull, "a balance row that loses its date");
    }

    /// <summary>PE5 R2 and R9: a request id of EOD's fits the row of a change of state, and there is one of each.</summary>
    [Test]
    public async Task A_change_of_state_takes_a_request_id_of_35_characters_once()
    {
        _made = await TestRun.FreshDatabase();
        var account = await AnAccount("A-1");
        const string longest = "EOD-DOR-2027-12-09-1234567890123456";
        await Succeeds(Change(account, "open", "dormant", longest));
        await Succeeds(Change(account, "open", "dormant", "EOD-DOR-2027-12-09-7"));
        await Succeeds(Change(account, "open", "dormant", "EOD-DOR-2027-12-10-7"));

        await IsRefused(Change(account, "open", "dormant", $"{longest}7"), TooLong, "a request id of 36 characters");
        await IsRefused(Change(account, "open", "dormant", longest), KeyBroken, "a second change under one request id");
        Assert.That(
            await Scalar(Database.Core, "SELECT COUNT(*) FROM core.AccountStateChange WHERE RequestId LIKE N'EOD-DOR-2027-12-09-%'"), Is.EqualTo(2), "those of one business date");
    }

    [Test]
    public async Task What_a_balance_row_does_not_take_of_a_hold_a_freeze_and_a_state()
    {
        _made = await TestRun.FreshDatabase();
        var (account, other) = (await AnAccount("A-1"), await AnotherAccount("A-2"));
        await Succeeds(Freeze(account));
        await Succeeds(Freeze(other, requestId: "freeze-2"));
        var freeze = (long)(await Scalar(Database.Core, $"SELECT AccountFreezeId FROM core.AccountFreeze WHERE AccountId = {account}"))!;
        var anothers = (long)(await Scalar(Database.Core, $"SELECT AccountFreezeId FROM core.AccountFreeze WHERE AccountId = {other}"))!;

        await IsRefused(Now(account, "AmountOnHold = -0.01"), ConstraintBroken, "an amount on hold below zero");
        await IsRefused(Now(account, "AccountState = N'gone'"), ConstraintBroken, "a word that is no state");
        await IsRefused(Now(account, $"AccountFreezeId = {anothers}, FreezeBlocks = N'debits'"), ConstraintBroken, "an account freeze of another account");
        await IsRefused(Now(account, $"AccountFreezeId = {freeze}, FreezeBlocks = N'allActivity'"), ConstraintBroken, "a freeze that is said to block more than it does");
        await IsRefused(Now(account, $"AccountFreezeId = {freeze}"), ConstraintBroken, "an account freeze and not what it blocks");
        await IsRefused(Now(account, "AccountState = N'closed', KeptBalance = 75"), ConstraintBroken, "a closed account that holds money");
        await IsRefused(Now(account, "AccountState = N'closed', AmountOnHold = 1"), ConstraintBroken, "a closed account with a hold");
        await IsRefused(Now(account, $"AccountState = N'closed', AccountFreezeId = {freeze}, FreezeBlocks = N'debits'"), ConstraintBroken, "a closed account that is frozen");
    }

    [Test]
    public async Task A_proof_run_is_written_and_never_changed_or_removed()
    {
        _made = await TestRun.FreshDatabase();
        var (date, at) = (BusinessDate.Of(2027, 3, 1), new DateTimeOffset(2027, 3, 1, 2, 0, 0, TimeSpan.Zero));
        await using (var context = AccountsStore.Contexts(Database.Core).Create())
        {
            context.ProofRuns.Add(new ProofRunRecord
            {
                RequestId = "proof-1", RunOn = date, Books = ProvedBooks.Agree, UnbalancedCurrencies = 0, DifferingGlAccounts = 0, DifferingAccounts = 0, RunBy = "local", RunAt = at,
            });
            await context.SaveChangesAsync();
        }

        await Succeeds(ProofRun("proof-2", "differ", 0, 1, 1));

        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(ProofRunId, ' ', RunOn, ' ', Books, ' ', RunBy) FROM core.ProofRun WHERE RequestId = N'proof-1'"),
            Is.EqualTo("1 2027-03-01 agree local"));
        await using (var again = AccountsStore.Contexts(Database.Core).Create())
        {
            var last = await again.ProofRuns.OrderByDescending(row => row.ProofRunId).FirstAsync();
            Assert.That((last.RequestId, last.RunOn, last.Books, last.RunBy, last.RunAt), Is.EqualTo(("proof-2", date, ProvedBooks.Differ, "local", at)));
            Assert.That((last.UnbalancedCurrencies, last.DifferingGlAccounts, last.DifferingAccounts), Is.EqualTo((0, 1, 1)));
        }

        Assert.That(await ErrorOf(Database.Core, "UPDATE core.ProofRun SET RunBy = RunBy"), Is.EqualTo(PermissionDenied), "update");
        Assert.That(await ErrorOf(Database.Core, "DELETE FROM core.ProofRun"), Is.EqualTo(PermissionDenied), "delete");
    }

    [Test]
    public async Task What_a_proof_run_does_not_take()
    {
        _made = await TestRun.FreshDatabase();
        await Succeeds(ProofRun("proof-1"));

        await IsRefused(ProofRun("proof-1"), KeyBroken, "a second proof run under one request id");
        await IsRefused(ProofRun("proof-2", "agree", 1), ConstraintBroken, "books that agree with a currency that is not balanced");
        await IsRefused(ProofRun("proof-2", "agree", differingAccounts: 1), ConstraintBroken, "books that agree with an account that differs");
        await IsRefused(ProofRun("proof-2", "differ"), ConstraintBroken, "books that differ in nothing");
        await IsRefused(ProofRun("proof-2", "proved"), ConstraintBroken, "a word that is none of the two");
        await IsRefused(ProofRun("proof-2", "differ", -1, 1), ConstraintBroken, "a count below zero");
        await IsRefused(ProofRun("proof-2", runBy: string.Empty), ConstraintBroken, "a proof run that nobody asked for");
    }

    [TestCase("Customer")]
    [TestCase("AccountBalance")]
    [TestCase("Hold")]
    [TestCase("HoldRelease")]
    [TestCase("AccountFreeze")]
    [TestCase("AccountFreezeLift")]
    [TestCase("AccountStateChange")]
    [TestCase("ProofRun")]
    public async Task Another_module_does_not_read_a_table_of_the_accounts(string table) =>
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

    private static string BalanceOf(long account, string currency = "NZD", int last = 0, string unusedSince = "'2027-03-01'") =>
        "INSERT INTO core.AccountBalance (AccountId, Currency, KeptBalance, LastLineNumber, AmountOnHold, AccountState, UnusedSince) " +
        $"VALUES ({account}, '{currency}', 0, {last}, 0, N'open', {unusedSince})";

    /// <summary>The chart, a customer and an account with its balance row, which holds nothing. Gives its account id.</summary>
    private async Task<long> AnAccount(string number)
    {
        await AChart();
        await Succeeds(Customer("C100001"));
        return await AnotherAccount(number);
    }

    private async Task<long> AnotherAccount(string number)
    {
        await Succeeds(Account(number));
        var account = await IdOf(number);
        await Succeeds(BalanceOf(account));
        return account;
    }

    private static string Now(long account, string set) => $"UPDATE core.AccountBalance SET {set} WHERE AccountId = {account}";

    private static string Hold(long account, string currency = "NZD", string amount = "30.00", string reason = "Test hold", string requestId = "hold-1") =>
        "INSERT INTO core.Hold (AccountId, Currency, Amount, Reason, PlacedOn, PlacedBy, PlacedAt, RequestId) " +
        $"VALUES ({account}, '{currency}', {amount}, N'{reason}', '2027-03-01', N'local', {At}, N'{requestId}')";

    private static string Release(long hold) =>
        $"INSERT INTO core.HoldRelease (HoldId, Reason, ReleasedOn, ReleasedBy, ReleasedAt) VALUES ({hold}, N'Test release', '2027-03-01', N'local', {At})";

    private static string Freeze(long account, string blocks = "debits", string requestId = "freeze-1") =>
        "INSERT INTO core.AccountFreeze (AccountId, Blocks, Reason, PlacedOn, PlacedBy, PlacedAt, RequestId) " +
        $"VALUES ({account}, N'{blocks}', N'Test freeze', '2027-03-01', N'local', {At}, N'{requestId}')";

    private static string Lift(long freeze) =>
        $"INSERT INTO core.AccountFreezeLift (AccountFreezeId, Reason, LiftedOn, LiftedBy, LiftedAt) VALUES ({freeze}, N'Test lifting', '2027-03-01', N'local', {At})";

    private static string Change(long account, string from, string to, string requestId = "change-1") =>
        "INSERT INTO core.AccountStateChange (AccountId, FromState, ToState, Reason, ChangedOn, ChangedBy, ChangedAt, RequestId) " +
        $"VALUES ({account}, N'{from}', N'{to}', N'Test change', '2027-03-01', N'local', {At}, N'{requestId}')";

    private static string ProofRun(
        string requestId, string books = "agree", int unbalancedCurrencies = 0, int differingGlAccounts = 0, int differingAccounts = 0, string runBy = "local") =>
        "INSERT INTO core.ProofRun (RequestId, RunOn, Books, UnbalancedCurrencies, DifferingGlAccounts, DifferingAccounts, RunBy, RunAt) " +
        $"VALUES (N'{requestId}', '2027-03-01', N'{books}', {unbalancedCurrencies}, {differingGlAccounts}, {differingAccounts}, N'{runBy}', {At})";

    private async Task Succeeds(string statement, string? why = null) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, why ?? statement);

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
