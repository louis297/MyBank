using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL1 R8 and R10: the step that sets the first business date.</summary>
public sealed class FirstBusinessDateTests : LedgerFixture
{
    private static readonly BusinessDate Next = First.AddDays(1);

    [Test]
    public async Task It_is_set_once_and_the_history_begins_with_it()
    {
        await Empty();

        var outcome = await Step().Set(First, CalendarMode.FastForward, "local", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new SetFirstBusinessDateOutcome.Set(First, CalendarMode.FastForward)));
        var record = await Record();
        Assert.That((record!.BusinessDate, record.CalendarMode, record.SetBy, record.SetAt), Is.EqualTo((First, CalendarMode.FastForward, "local", Afternoon)));
        Assert.That(await History(), Is.EqualTo(new[] { (First, BusinessDateState.Open, Afternoon) }));

        Clock.Advance(TimeSpan.FromHours(1));
        Assert.That(await Step().Set(First, CalendarMode.FastForward, "another", CancellationToken.None), Is.EqualTo(new SetFirstBusinessDateOutcome.AlreadySet(First, CalendarMode.FastForward)));
        var otherwise = new SetFirstBusinessDateOutcome.SetOtherwise(First, CalendarMode.FastForward);
        Assert.That(await Step().Set(Next, CalendarMode.FastForward, "another", CancellationToken.None), Is.EqualTo(otherwise));
        Assert.That(await Step().Set(First, CalendarMode.RealCalendar, "another", CancellationToken.None), Is.EqualTo(otherwise));
        Assert.That(await Step().Set(First, null, "another", CancellationToken.None), Is.EqualTo(otherwise));

        Assert.That(((await Record())!.SetBy, (await Record())!.SetAt), Is.EqualTo(("local", Afternoon)));
        Assert.That(await History(), Has.Count.EqualTo(1));
        Assert.That(StepLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Set the first business date 2027-03-01, with the calendar mode fastForward, asked for by local."),
        }));
    }

    [Test]
    public async Task With_no_mode_it_is_on_the_real_calendar_which_takes_a_date_long_past()
    {
        await Empty();

        var outcome = await Step().Set(BusinessDate.Of(2020, 1, 1), null, "local", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new SetFirstBusinessDateOutcome.Set(BusinessDate.Of(2020, 1, 1), CalendarMode.RealCalendar)));
        Assert.That((await Record())!.CalendarMode, Is.EqualTo(CalendarMode.RealCalendar));
    }

    [Test]
    public async Task On_the_real_calendar_a_date_that_New_Zealand_has_not_reached_is_not_taken()
    {
        await Empty();
        Clock.SetUtcNow(new DateTimeOffset(2027, 3, 1, 10, 59, 0, TimeSpan.Zero));

        var outcome = await Step().Set(Next, CalendarMode.RealCalendar, "local", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new SetFirstBusinessDateOutcome.LaterThanCalendar(new DateOnly(2027, 3, 1))));
        Assert.That((await Record(), (await History()).Count), Is.EqualTo(((object?)null, 0)));

        Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Step().Set(Next, CalendarMode.RealCalendar, "local", CancellationToken.None), Is.EqualTo(new SetFirstBusinessDateOutcome.Set(Next, CalendarMode.RealCalendar)));
    }

    [TestCase("2027-03-01T10:59:00Z", 1, false)]
    [TestCase("2027-03-01T10:59:00Z", 2, true)]
    [TestCase("2027-03-01T11:00:00Z", 2, false)]
    [TestCase("2027-03-01T11:00:00Z", 3, true)]
    public void On_the_real_calendar_the_calendar_date_in_the_banks_time_zone_decides(string at, int day, bool later)
    {
        var instant = DateTimeOffset.Parse(at, System.Globalization.CultureInfo.InvariantCulture);

        Assert.That(FirstBusinessDates.IsLaterThanTheCalendar(BusinessDate.Of(2027, 3, day), CalendarMode.RealCalendar, Zone, instant, out var calendarDate), Is.EqualTo(later));
        Assert.That(calendarDate, Is.EqualTo(new DateOnly(2027, 3, at.Contains("T10", StringComparison.Ordinal) ? 1 : 2)));
        Assert.That(FirstBusinessDates.IsLaterThanTheCalendar(BusinessDate.Of(2027, 3, day), CalendarMode.FastForward, Zone, instant, out _), Is.False);
    }

    [Test]
    public async Task In_fast_forward_a_date_years_ahead_is_taken()
    {
        await Empty();

        var outcome = await Step().Set(BusinessDate.Of(2030, 1, 1), CalendarMode.FastForward, "local", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new SetFirstBusinessDateOutcome.Set(BusinessDate.Of(2030, 1, 1), CalendarMode.FastForward)));
    }

    [Test]
    public async Task Of_two_at_once_one_sets_it()
    {
        await Empty();

        var outcomes = await Task.WhenAll(
            Step().Set(First, CalendarMode.FastForward, "one", CancellationToken.None),
            Step().Set(Next, CalendarMode.FastForward, "other", CancellationToken.None));

        var set = outcomes.OfType<SetFirstBusinessDateOutcome.Set>().Single();
        Assert.That(outcomes, Has.One.EqualTo(new SetFirstBusinessDateOutcome.SetOtherwise(set.Date, CalendarMode.FastForward)));
        Assert.That((await Record())!.BusinessDate, Is.EqualTo(set.Date));
        Assert.That((await History()).Select(row => (row.Date, row.State)), Is.EqualTo(new[] { (set.Date, BusinessDateState.Open) }));
    }

    /// <summary>The test makes the database fail when both rows are written, and before the step commits.</summary>
    [Test]
    public async Task A_step_that_is_rolled_back_after_its_two_writes_leaves_neither()
    {
        await Empty();
        foreach (var table in new[] { "FirstBusinessDate", "BusinessDateChange" })
        {
            await Scalar(
                Database.Owner,
                $"CREATE TRIGGER core.Fail{table} ON core.{table} AFTER INSERT AS " +
                "IF EXISTS (SELECT * FROM core.FirstBusinessDate) AND EXISTS (SELECT * FROM core.BusinessDateChange) THROW 50001, N'both are written', 1;");
        }

        Assert.That(
            () => Step().Set(First, CalendarMode.FastForward, "local", CancellationToken.None),
            Throws.InnerException.InstanceOf<SqlException>().With.InnerException.Message.Contains("both are written"));

        Assert.That((await Record(), (await History()).Count), Is.EqualTo(((object?)null, 0)));
    }

    [Test]
    public async Task While_another_holds_the_lock_it_is_to_be_tried_again_later()
    {
        await Empty();
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Shared");

        Assert.That(await Step(Short).Set(First, CalendarMode.FastForward, "local", CancellationToken.None), Is.EqualTo(new SetFirstBusinessDateOutcome.TryAgainLater()));

        Assert.That(await Record(), Is.Null);
    }
}
