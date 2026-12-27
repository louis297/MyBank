using Microsoft.EntityFrameworkCore;
using MyBank.Core.Interest.Store;
using MyBank.Core.Interest.Tests.Support;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Interest.Tests;

/// <summary>
/// PE6 R1 to R3: what the database keeps of interest adjustments, of their days and of interest write-offs, whatever the code does. Each test is connected as the
/// module login and writes these rows itself, on a fresh database with an account that holds money and has two accruals.
/// </summary>
public sealed class AdjustmentRightsTests : InterestFixture
{
    private const int PermissionDenied = 229;
    private const int ConstraintBroken = 547;
    private const int KeyBroken = 2627;
    private const string At = "'2026-11-01T02:00:00+00:00'";

    private long _account;
    private long _posting;

    [SetUp]
    public async Task AnAccountWithTwoAccruals()
    {
        await Start();
        WroteWrongInterest = true;
        _account = (await IdOf(await AccountThatHolds(1000m))).Value;
        _posting = (long)(await Scalar(Database.Core, "SELECT PostingId FROM core.Posting"))!;
        foreach (var day in new[] { 1, 2 })
        {
            await Succeeds($"INSERT INTO core.Accrual (AccountId, BusinessDate, Currency, Amount, Balance, RateSetNumber) VALUES ({_account}, '{Day(day)}', 'NZD', 0.1, 1000, 1)");
        }
    }

    [Test]
    public async Task The_model_writes_an_adjustment_its_days_and_a_write_off_and_reads_them_back()
    {
        var at = Clock.GetUtcNow();
        await using (var context = InterestStore.Contexts(Database.Core).Create())
        {
            context.Add(new InterestAdjustmentRecord { AccountId = _account, BusinessDate = Day(5), Currency = Nzd, Amount = Unrounded(-0.075m), FirstValueDate = Day(2) });
            await context.SaveChangesAsync();
            context.Add(new InterestAdjustmentDayRecord
            {
                AccountId = _account, BusinessDate = Day(5), AccrualDate = Day(2), Currency = Nzd, BalanceBefore = NzdOf(20m), BalanceAfter = NzdOf(-80m), RateSetNumber = 1,
                Amount = Unrounded(-0.075m),
            });
            context.Add(new InterestWriteOffRecord
            {
                AccountId = _account, BusinessDate = Day(6), Currency = Nzd, AccruedInterest = Unrounded(-2.9991m), Amount = NzdOf(3m), PostingId = _posting, Reason = "Booked in error",
                WrittenOffBy = "ana", WrittenOffAt = at,
            });
            await context.SaveChangesAsync();
        }

        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(BusinessDate, ' ', Currency, ' ', Amount, ' ', FirstValueDate) FROM core.InterestAdjustment"),
            Is.EqualTo("2026-11-05 NZD -0.07500000 2026-11-02"));
        Assert.That(
            await Scalar(
                Database.Core, "SELECT CONCAT(BusinessDate, ' ', AccrualDate, ' ', Currency, ' ', BalanceBefore, ' ', BalanceAfter, ' ', RateSetNumber, ' ', Amount) FROM core.InterestAdjustmentDay"),
            Is.EqualTo("2026-11-05 2026-11-02 NZD 20.0000 -80.0000 1 -0.07500000"));
        Assert.That(
            await Scalar(Database.Core, "SELECT CONCAT(BusinessDate, ' ', Currency, ' ', AccruedInterest, ' ', Amount, ' ', WrittenOffBy) FROM core.InterestWriteOff"),
            Is.EqualTo("2026-11-06 NZD -2.99910000 3.0000 ana"));

        await using var again = InterestStore.Contexts(Database.Core).Create();
        var adjustment = await again.InterestAdjustments.SingleAsync(row => row.AccountId == _account && row.BusinessDate == Day(5));
        var day = await again.InterestAdjustmentDays.SingleAsync(row => row.AccrualDate == Day(2));
        var writeOff = await again.InterestWriteOffs.SingleAsync(row => row.BusinessDate == Day(6));
        Assert.That((adjustment.Amount, adjustment.FirstValueDate), Is.EqualTo((Unrounded(-0.075m), Day(2))));
        Assert.That((day.BalanceBefore, day.BalanceAfter, day.RateSetNumber, day.Amount), Is.EqualTo((NzdOf(20m), NzdOf(-80m), 1, Unrounded(-0.075m))));
        Assert.That(
            (writeOff.AccountId, writeOff.AccruedInterest, writeOff.Amount, writeOff.PostingId, writeOff.Reason, writeOff.WrittenOffBy, writeOff.WrittenOffAt),
            Is.EqualTo((_account, Unrounded(-2.9991m), NzdOf(3m), _posting, "Booked in error", "ana", at)));
    }

    [Test]
    public async Task An_adjustment_is_one_for_an_account_and_a_date_and_what_it_cannot_be()
    {
        await Succeeds(Adjustment());
        await Succeeds(Adjustment(date: "2026-11-06", amount: "-0.5"));
        await Succeeds(Adjustment(date: "2026-11-07", amount: "0"));

        await IsRefused(Adjustment(amount: "0.2"), KeyBroken, "a second interest adjustment of one account and date");
        await IsRefused(Adjustment(date: "2026-11-08", currency: "USD"), ConstraintBroken, "an interest adjustment in another currency than its account");
        await IsRefused(Adjustment(date: "2026-11-08", account: _account + 1), ConstraintBroken, "an interest adjustment of an account that is not there");
        await IsRefused(Adjustment(date: "2026-11-08", firstValueDate: "2026-11-08"), ConstraintBroken, "a first value date that is the business date");
    }

    [Test]
    public async Task An_adjusted_day_is_one_for_an_adjustment_and_an_accrual_and_what_it_cannot_be()
    {
        await Succeeds(Adjustment());
        await Succeeds(Adjustment(date: "2026-11-02"));
        await Succeeds(AdjustedDay());
        await Succeeds(AdjustedDay(day: "2026-11-02", amount: "-0.1"));

        await IsRefused(AdjustedDay(amount: "0.2"), KeyBroken, "a second adjusted day of one adjustment and accrual date");
        await IsRefused(AdjustedDay(date: "2026-11-06"), ConstraintBroken, "an adjusted day of an adjustment that is not there");
        await IsRefused(AdjustedDay(day: "2026-11-03"), ConstraintBroken, "an adjusted day of a date that has no accrual of the account");
        await IsRefused(AdjustedDay(date: "2026-11-02", currency: "USD"), ConstraintBroken, "an adjusted day in another currency than its account");
        await IsRefused(AdjustedDay(date: "2026-11-02", rateSet: 0), ConstraintBroken, "an adjusted day by the rate set 0");
        await IsRefused(AdjustedDay(date: "2026-11-02", day: "2026-11-02"), ConstraintBroken, "an adjusted day of the business date of its adjustment");
    }

    [Test]
    public async Task A_write_off_is_one_for_an_account_and_a_date_and_one_for_a_posting_and_what_it_cannot_be()
    {
        await AccountThatHolds(5m);
        var other = (long)(await Scalar(Database.Core, "SELECT MAX(PostingId) FROM core.Posting"))!;
        await Succeeds(WriteOff());

        await IsRefused(WriteOff(posting: other), KeyBroken, "a second write-off of one account and date");
        await IsRefused(WriteOff(date: "2026-11-06"), KeyBroken, "a second write-off of one posting");
        await IsRefused(WriteOff(date: "2026-11-06", posting: other + 100), ConstraintBroken, "a write-off of a posting that is not there");
        await IsRefused(WriteOff(date: "2026-11-06", posting: other, account: _account + 100), ConstraintBroken, "a write-off of an account that is not there");
        await IsRefused(WriteOff(date: "2026-11-06", posting: other, accrued: "0.5"), ConstraintBroken, "a write-off of accrued interest above zero");
        await IsRefused(WriteOff(date: "2026-11-06", posting: other, amount: "0"), ConstraintBroken, "a write-off of no money");
        await IsRefused(WriteOff(date: "2026-11-06", posting: other, reason: string.Empty), ConstraintBroken, "a write-off without a reason");
        await IsRefused(WriteOff(date: "2026-11-06", posting: other, by: string.Empty), ConstraintBroken, "a write-off that nobody asked for");
        await IsRefused(WriteOff(date: "2026-11-06", posting: other, currency: "USD"), ConstraintBroken, "a write-off in another currency than its account");
        await Succeeds(WriteOff(date: "2026-11-06", posting: other));
    }

    [Test]
    public async Task What_is_written_once_is_never_changed_and_never_removed()
    {
        await Succeeds(Adjustment());
        await Succeeds(AdjustedDay());
        await Succeeds(WriteOff());

        foreach (var table in new[] { "InterestAdjustmentDay", "InterestAdjustment", "InterestWriteOff" })
        {
            await IsRefused($"UPDATE core.{table} SET Amount = 1", PermissionDenied, $"a change of a row of {table}");
            await IsRefused($"DELETE FROM core.{table}", PermissionDenied, $"a deletion from {table}");
        }
    }

    [Test]
    public async Task Another_module_does_not_read_what_changed_of_interest() =>
        Assert.That(await ErrorOf(Database.Channels, "SELECT * FROM core.InterestAdjustment"), Is.EqualTo(PermissionDenied));

    private async Task Succeeds(string statement) => Assert.That(await ErrorOf(Database.Core, statement), Is.Null, statement);

    private async Task IsRefused(string statement, int error, string what) => Assert.That(await ErrorOf(Database.Core, statement), Is.EqualTo(error), what);

    private string Adjustment(string date = "2026-11-05", string amount = "0.1", string currency = "NZD", string firstValueDate = "2026-11-01", long? account = null) =>
        $"INSERT INTO core.InterestAdjustment (AccountId, BusinessDate, Currency, Amount, FirstValueDate) VALUES ({account ?? _account}, '{date}', '{currency}', {amount}, '{firstValueDate}')";

    private string AdjustedDay(string date = "2026-11-05", string day = "2026-11-01", string amount = "0.1", string currency = "NZD", int rateSet = 1) =>
        "INSERT INTO core.InterestAdjustmentDay (AccountId, BusinessDate, AccrualDate, Currency, BalanceBefore, BalanceAfter, RateSetNumber, Amount) " +
        $"VALUES ({_account}, '{date}', '{day}', '{currency}', 1000, 2000, {rateSet}, {amount})";

    private string WriteOff(
        string date = "2026-11-05", string accrued = "-2.9991", string amount = "3", string reason = "Booked in error", string by = "ana", string currency = "NZD", long? account = null,
        long? posting = null) =>
        "INSERT INTO core.InterestWriteOff (AccountId, BusinessDate, Currency, AccruedInterest, Amount, PostingId, Reason, WrittenOffBy, WrittenOffAt) " +
        $"VALUES ({account ?? _account}, '{date}', '{currency}', {accrued}, {amount}, {posting ?? _posting}, N'{reason}', N'{by}', {At})";
}
