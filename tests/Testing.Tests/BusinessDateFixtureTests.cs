using Microsoft.Data.SqlClient;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;
using MyBank.Testing.Tests.Support;

namespace MyBank.Testing.Tests;

/// <summary>CL1 R30: the first business date that Testing gives a test database.</summary>
public sealed class BusinessDateFixtureTests
{
    private const string Record = "SELECT CONCAT(BusinessDate, ' ', CalendarMode, ' ', SetBy) FROM core.FirstBusinessDate";

    [Test]
    public async Task The_shared_test_database_has_a_first_business_date_years_ahead_in_fast_forward()
    {
        var shared = await TestRun.SharedDatabase();
        var setAt = await Sql.Scalar(shared.Core, "SELECT SetAt FROM core.FirstBusinessDate");
        var again = await TestRun.SharedDatabase();

        Assert.That(await Sql.Scalar(shared.Core, Record), Is.EqualTo("2030-01-01 fastForward test-fixture"));
        Assert.That(again.Name, Is.EqualTo(shared.Name));
        Assert.That(await Sql.Scalar(again.Core, "SELECT SetAt FROM core.FirstBusinessDate"), Is.EqualTo(setAt));
        Assert.That(await BusinessDateHistory.Problems(shared), Is.Empty);
    }

    [Test]
    public async Task A_fresh_test_database_has_none_unless_the_test_asks_for_one()
    {
        await using var without = await TestRun.FreshDatabase();
        await using var with = await TestRun.FreshDatabase(
            first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.RealCalendar, new At(new DateTimeOffset(2027, 3, 1, 2, 0, 0, TimeSpan.Zero))));

        Assert.That(await Sql.Scalar(without.Core, "SELECT COUNT(*) FROM core.FirstBusinessDate"), Is.Zero);
        Assert.That(await Sql.Scalar(with.Core, Record), Is.EqualTo("2027-03-01 realCalendar test-fixture"));
        Assert.That(await BusinessDateHistory.Problems(with), Is.Empty);
    }

    [Test]
    public void A_first_business_date_that_the_real_calendar_has_not_reached_is_a_fault_of_the_test() =>
        Assert.That(
            () => TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(9999, 1, 1), CalendarMode.RealCalendar)),
            Throws.InvalidOperationException.With.Message.Contains("9999-01-01"));

    [Test]
    public void An_empty_test_database_has_no_table_for_one() =>
        Assert.That(() => TestRun.FreshDatabase(empty: true, first: FirstBusinessDate.Shared), Throws.ArgumentException);

    /// <summary>PE3 R29: a date that the fixture closed has what one that a host closed has.</summary>
    [Test]
    public async Task The_business_date_of_a_fresh_test_database_is_moved_on_by_runs_of_EOD()
    {
        await using var fresh = await TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward));

        await fresh.MoveTheBusinessDateOn(3);

        Assert.That(await Sql.Scalar(fresh.Core, "SELECT CONCAT(MAX(BusinessDate), ' ', COUNT(*)) FROM core.BusinessDateChange"), Is.EqualTo("2027-03-04 10"));
        Assert.That(
            await Sql.Scalar(
                fresh.Core,
                "SELECT STRING_AGG(CONCAT(begun.BusinessDate, ' ', begun.Step, ' ', ended.Counted), ', ') WITHIN GROUP (ORDER BY begun.EodStepId) " +
                "FROM core.EodStepBegun AS begun LEFT JOIN core.EodStepEnded AS ended ON ended.EodStepId = begun.EodStepId"),
            Is.EqualTo(string.Join(", ", new[] { "2027-03-01", "2027-03-02", "2027-03-03" }.Select(date => $"{date} payInterest 0, {date} accrueInterest 0, {date} adjustInterest 0, {date} makeDormant 0, {date} proveBooks 0"))));
        Assert.That(
            await Sql.Scalar(fresh.Core, "SELECT STRING_AGG(CONCAT(RequestId, ' ', RunOn, ' ', RunBy), ', ') WITHIN GROUP (ORDER BY ProofRunId) FROM core.ProofRun"),
            Is.EqualTo("EOD-PROOF-2027-03-01 2027-03-01 eod, EOD-PROOF-2027-03-02 2027-03-02 eod, EOD-PROOF-2027-03-03 2027-03-03 eod"));
        Assert.That(await BusinessDateHistory.Problems(fresh), Is.Empty);
        Assert.That(await EodRuns.Problems(fresh), Is.Empty);
        Assert.That(await InterestBooks.Problems(fresh), Is.Empty);
    }

    [Test]
    public async Task The_business_date_is_not_moved_on_while_another_EOD_is_at_work()
    {
        await using var fresh = await TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward));
        await using var another = new SqlConnection(fresh.Core);
        await another.OpenAsync();
        await using var held = await SessionLock.TryTake(another, "MyBank.Core.Eod", CancellationToken.None);

        await Assert.ThatAsync(() => fresh.MoveTheBusinessDateOn(1), Throws.InvalidOperationException);

        Assert.That(await Sql.Scalar(fresh.Core, "SELECT COUNT(*) FROM core.BusinessDateChange"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_date_that_does_not_close_is_a_fault_of_the_test()
    {
        await using var never = await TestRun.FreshDatabase();

        Assert.That(() => never.MoveTheBusinessDateOn(1), Throws.InvalidOperationException);
    }

    [Test]
    public async Task The_business_date_of_the_shared_test_database_is_not_moved()
    {
        var shared = await TestRun.SharedDatabase();

        Assert.That(() => shared.MoveTheBusinessDateOn(1), Throws.InvalidOperationException);

        Assert.That(await Sql.Scalar(shared.Core, "SELECT COUNT(*) FROM core.BusinessDateChange"), Is.EqualTo(1));
        Assert.That(await Sql.Scalar(shared.Core, "SELECT COUNT(*) FROM core.EodStepBegun"), Is.Zero);
        Assert.That(await Sql.Scalar(shared.Core, "SELECT COUNT(*) FROM core.ProofRun WHERE RequestId LIKE N'EOD-%'"), Is.Zero);
    }

    private sealed class At(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }
}
