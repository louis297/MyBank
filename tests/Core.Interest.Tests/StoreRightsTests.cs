using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using MyBank.Core.Interest.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Interest.Tests;

/// <summary>
/// PE2 R5 to R7: what the database keeps of accruals, of accrued interest and of interest payments, whatever the code does. Each test is connected as the
/// module login and writes these rows itself, on a fresh database with one account that holds money.
/// </summary>
public sealed class StoreRightsTests
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const string At = "'2026-11-01T02:00:00+00:00'";

    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly BusinessDate First = BusinessDate.Of(2026, 11, 1);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 1, 2, 0, 0, TimeSpan.Zero));

    private TestDatabase? _made;
    private long _account;
    private long _posting;

    private TestDatabase Database => _made ?? throw new InvalidOperationException("The test made no database.");

    [SetUp]
    public async Task AnAccountThatHoldsMoney()
    {
        _made = await TestRun.FreshDatabase(first: new FirstBusinessDate(First, CalendarMode.FastForward, _clock), currencies: [Nzd]);
        await Database.OpenAccountWith(Money.Of(1000m, Nzd), clock: _clock);
        _account = (long)(await Scalar(Database.Core, "SELECT AccountId FROM core.Account"))!;
        _posting = (long)(await Scalar(Database.Core, "SELECT PostingId FROM core.Posting"))!;
    }

    [TearDown]
    public async Task LetTheDatabaseGo()
    {
        if (_made is not null)
        {
            await _made.DisposeAsync();
        }
    }

    [Test]
    public async Task The_model_writes_an_accrual_an_interest_row_and_an_interest_payment_and_reads_them_back()
    {
        var (day, at) = (UnroundedAmount.FromCalculation(0.194071m, Nzd), _clock.GetUtcNow());
        await using (var context = InterestStore.Contexts(Database.Core).Create())
        {
            context.Add(new AccrualRecord { AccountId = _account, BusinessDate = First, Currency = Nzd, Amount = day, Balance = Money.Of(1940.71m, Nzd), RateSetNumber = 1 });
            context.Add(new AccruedInterestRecord { AccountId = _account, Currency = Nzd, Amount = day, AccruedThrough = First });
            context.Add(new InterestPaymentRecord
            {
                AccountId = _account, BusinessDate = First, Currency = Nzd, AccruedInterest = day, Amount = Money.Of(0.19m, Nzd), PostingId = _posting, OffCycle = true,
                PaidBy = "ana", PaidAt = at,
            });
            await context.SaveChangesAsync();
        }

        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(BusinessDate, ' ', Currency, ' ', Amount, ' ', Balance, ' ', RateSetNumber) FROM core.Accrual"),
            Is.EqualTo("2026-11-01 NZD 0.19407100 1940.7100 1"));
        Assert.That(await Scalar(Database.Core, "SELECT CONCAT(Currency, ' ', Amount, ' ', AccruedThrough) FROM core.AccruedInterest"), Is.EqualTo("NZD 0.19407100 2026-11-01"));
        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(BusinessDate, ' ', Currency, ' ', AccruedInterest, ' ', Amount, ' ', OffCycle, ' ', PaidBy) FROM core.InterestPayment"),
            Is.EqualTo("2026-11-01 NZD 0.19407100 0.1900 1 ana"));

        await using var again = InterestStore.Contexts(Database.Core).Create();
        var accrual = await again.Accruals.SingleAsync(row => row.AccountId == _account && row.BusinessDate == First);
        var accrued = await again.AccruedInterest.SingleAsync();
        var payment = await again.InterestPayments.SingleAsync(row => row.BusinessDate == First);
        Assert.That((accrual.Amount, accrual.Balance, accrual.RateSetNumber), Is.EqualTo((day, Money.Of(1940.71m, Nzd), 1)));
        Assert.That((accrued.AccountId, accrued.Amount, accrued.AccruedThrough), Is.EqualTo((_account, day, First)));
        Assert.That(
            (payment.AccountId, payment.AccruedInterest, payment.Amount, payment.PostingId, payment.OffCycle, payment.PaidBy, payment.PaidAt),
            Is.EqualTo((_account, day, Money.Of(0.19m, Nzd), _posting, true, "ana", at)));
    }

    [Test]
    public async Task An_accrual_is_one_for_an_account_and_a_date_and_what_it_cannot_be()
    {
        await Succeeds(Accrual());
        await Succeeds(Accrual(date: "2026-11-02", amount: "0", balance: "-5"));

        await IsRefused(Accrual(), KeyBroken, "a second accrual of one account and date");
        await IsRefused(Accrual(date: "2026-11-03", amount: "-0.00000001"), ConstraintBroken, "an accrual below zero");
        await IsRefused(Accrual(date: "2026-11-03", currency: "USD"), ConstraintBroken, "an accrual in another currency than its account");
        await IsRefused(Accrual(date: "2026-11-03", account: _account + 1), ConstraintBroken, "an accrual of an account that is not there");
        await IsRefused(Accrual(date: "2026-11-03", rateSet: 0), ConstraintBroken, "an accrual by the rate set 0");
    }

    [Test]
    public async Task An_account_has_one_interest_row_which_moves_and_may_go_below_zero()
    {
        await Succeeds(Accrued());
        await Succeeds("UPDATE core.AccruedInterest SET Amount = -0.5, AccruedThrough = '2026-11-02'");

        await IsRefused(Accrued(), KeyBroken, "a second row of one account");
        await IsRefused(Accrued(account: _account + 1), ConstraintBroken, "a row of an account that is not there");
        await IsRefused("UPDATE core.AccruedInterest SET Currency = 'USD'", ConstraintBroken, "accrued interest in another currency than its account");
    }

    [Test]
    public async Task An_interest_payment_is_one_for_an_account_and_a_date_and_one_for_a_posting_and_what_it_cannot_be()
    {
        await Database.OpenAccountWith(Money.Of(5m, Nzd), clock: _clock);
        var other = (long)(await Scalar(Database.Core, "SELECT MAX(PostingId) FROM core.Posting"))!;
        await Succeeds(Payment());

        await IsRefused(Payment(posting: other), KeyBroken, "a second interest payment of one account and date");
        await IsRefused(Payment(date: "2026-11-02"), KeyBroken, "a second interest payment of one posting");
        await IsRefused(Payment(date: "2026-11-02", posting: other + 100), ConstraintBroken, "an interest payment of a posting that is not there");
        await IsRefused(Payment(date: "2026-11-02", posting: other, account: _account + 100), ConstraintBroken, "an interest payment of an account that is not there");
        await IsRefused(Payment(date: "2026-11-02", posting: other, amount: "0"), ConstraintBroken, "an interest payment of zero");
        await IsRefused(Payment(date: "2026-11-02", posting: other, accrued: "0"), ConstraintBroken, "an interest payment of no accrued interest");
        await IsRefused(Payment(date: "2026-11-02", posting: other, paidBy: string.Empty), ConstraintBroken, "an interest payment that nobody asked for");
        await IsRefused(Payment(date: "2026-11-02", posting: other, currency: "USD"), ConstraintBroken, "an interest payment in another currency than its account");
        await Succeeds(Payment(date: "2026-11-02", posting: other));
    }

    /// <summary>R19: a write names the figure that it changes from.</summary>
    [Test]
    public async Task A_write_of_an_interest_row_that_has_moved_since_it_was_read_changes_nothing_and_fails()
    {
        await Succeeds(Accrued());
        await using var context = InterestStore.Contexts(Database.Core).Create();
        var row = await context.AccruedInterest.SingleAsync();
        await Succeeds("UPDATE core.AccruedInterest SET Amount = 0.3");
        row.Amount = UnroundedAmount.FromCalculation(0.2m, Nzd);

        Assert.That(() => context.SaveChangesAsync(), Throws.InstanceOf<DbUpdateConcurrencyException>());

        Assert.That(await Scalar(Database.Core, "SELECT Amount FROM core.AccruedInterest"), Is.EqualTo(0.3m));
    }

    [Test]
    public async Task What_is_written_once_is_never_changed_and_no_interest_row_is_removed()
    {
        await Succeeds(Accrual());
        await Succeeds(Accrued());
        await Succeeds(Payment());

        await IsRefused("UPDATE core.Accrual SET Amount = 0", PermissionDenied, "a change of an accrual");
        await IsRefused("UPDATE core.InterestPayment SET Amount = 1", PermissionDenied, "a change of an interest payment");
        foreach (var table in new[] { "Accrual", "AccruedInterest", "InterestPayment" })
        {
            await IsRefused($"DELETE FROM core.{table}", PermissionDenied, $"a deletion from {table}");
        }
    }

    [Test]
    public async Task Another_module_does_not_read_what_accounts_earn() =>
        Assert.That(await ErrorOf(Database.Channels, "SELECT * FROM core.Accrual"), Is.EqualTo(PermissionDenied));

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, statement);

    private async Task IsRefused(string statement, int error, string what) => Assert.That(await ErrorOf(Database.Core, statement), Is.EqualTo(error), what);

    private string Accrual(string date = "2026-11-01", string amount = "0.1", string balance = "1000", string currency = "NZD", long? account = null, int rateSet = 1) =>
        $"INSERT INTO core.Accrual (AccountId, BusinessDate, Currency, Amount, Balance, RateSetNumber) VALUES ({account ?? _account}, '{date}', '{currency}', {amount}, {balance}, {rateSet})";

    private string Accrued(long? account = null) =>
        $"INSERT INTO core.AccruedInterest (AccountId, Currency, Amount, AccruedThrough) VALUES ({account ?? _account}, 'NZD', 0.1, '2026-11-01')";

    private string Payment(
        string date = "2026-11-01", string currency = "NZD", string accrued = "0.1", string amount = "0.1", string paidBy = "eod", long? account = null, long? posting = null) =>
        "INSERT INTO core.InterestPayment (AccountId, BusinessDate, Currency, AccruedInterest, Amount, PostingId, OffCycle, PaidBy, PaidAt) " +
        $"VALUES ({account ?? _account}, '{date}', '{currency}', {accrued}, {amount}, {posting ?? _posting}, 0, N'{paidBy}', {At})";
}
