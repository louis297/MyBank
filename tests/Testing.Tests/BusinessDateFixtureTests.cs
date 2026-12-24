using MyBank.Core.Ledger.Domain;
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

    [Test]
    public async Task The_business_date_of_a_fresh_test_database_is_moved_on_by_closes()
    {
        await using var fresh = await TestRun.FreshDatabase(first: new FirstBusinessDate(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward));

        await fresh.MoveTheBusinessDateOn(3);

        Assert.That(await Sql.Scalar(fresh.Core, "SELECT CONCAT(MAX(BusinessDate), ' ', COUNT(*)) FROM core.BusinessDateChange"), Is.EqualTo("2027-03-04 10"));
        Assert.That(await BusinessDateHistory.Problems(fresh), Is.Empty);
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
    }

    private sealed class At(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }
}
