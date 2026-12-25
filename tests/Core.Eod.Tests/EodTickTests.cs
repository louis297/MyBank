using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Tests;

/// <summary>CL1 R20, R21 and R23: one tick of EOD. The history is checked after each test (R31).</summary>
public sealed class EodTickTests : EodFixture
{
    private const string BusinessDateGauge = "mybank.core.business_date";
    private const string TakingBusinessGauge = "mybank.core.business_date.taking_business";
    private const string DaysBehindGauge = "mybank.core.business_date.days_behind";

    private static readonly BusinessDate Second = First.AddDays(1);
    private static readonly DateTimeOffset DueAt = new(2027, 3, 1, 11, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task In_fast_forward_a_tick_closes_the_date_that_was_asked_for_and_no_more()
    {
        await InFastForward();
        await Request(First);
        Clock.Advance(TimeSpan.FromMinutes(1));

        await Tick();

        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        var request = (await Requests()).Single();
        Assert.That((request.State, request.RefusalReason, request.EndedAt), Is.EqualTo((CloseRequestState.Done, (CloseRefusalReason?)null, (DateTimeOffset?)Clock.GetUtcNow())));
        Assert.That(Meter.Closed, Is.EqualTo(1));
        Assert.That(Meter.Of(BusinessDateGauge), Is.EqualTo(new[] { (BusinessDateGauge, 20270302L, "fastForward") }));
        Assert.That(Meter.Of(TakingBusinessGauge).Select(row => row.Value), Is.EqualTo(new[] { 1L }));
        Assert.That(Meter.Of(DaysBehindGauge), Is.Empty);
    }

    [Test]
    public async Task A_request_whose_date_closed_without_EOD_is_done_at_the_next_tick()
    {
        await InFastForward();
        await Request(First);
        await Close(First);

        await Tick();

        Assert.That((await Requests()).Single().State, Is.EqualTo(CloseRequestState.Done));
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(Meter.Closed, Is.Zero);
    }

    [Test]
    public async Task In_fast_forward_with_no_request_a_tick_changes_nothing_however_late_it_is()
    {
        await InFastForward();
        Clock.Advance(TimeSpan.FromDays(400));

        await Tick();

        Assert.That(await Stands(), Is.EqualTo((First, BusinessDateState.Open)));
        Assert.That(EodLog.Entries, Is.Empty);
    }

    [Test]
    public async Task A_core_that_was_never_started_has_no_work_for_EOD()
    {
        await Empty();

        await Tick();

        Assert.That(await History(), Is.Empty);
        Assert.That(EodLog.Entries.Select(entry => entry.Level), Has.None.GreaterThan(LogLevel.Information));
        Assert.That(Meter.Of(BusinessDateGauge), Is.Empty);
    }

    [Test]
    public async Task A_date_that_is_closing_is_finished_with_no_request()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);

        await Tick();

        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(Meter.Closed, Is.EqualTo(1));
    }

    [Test]
    public async Task On_the_real_calendar_a_date_that_is_not_due_stays_open_and_a_request_for_it_is_refused_for_good()
    {
        await OnTheRealCalendar();
        await Tick();
        Assert.That(await Stands(), Is.EqualTo((First, BusinessDateState.Open)));

        await Request(First);
        await Tick();
        var refused = (await Requests()).Single();
        Assert.That((refused.State, refused.RefusalReason, refused.EndedAt), Is.EqualTo((CloseRequestState.Refused, (CloseRefusalReason?)CloseRefusalReason.NotDue, (DateTimeOffset?)Afternoon)));
        Assert.That(await Stands(), Is.EqualTo((First, BusinessDateState.Open)));
        Assert.That(EodLog.Entries, Is.Empty);
        Assert.That(EndingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "Refused the request to close the business date 2027-03-01: notDue."),
        }));

        Clock.SetUtcNow(DueAt);
        await Tick();
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(((await Requests()).Single().State, (await Requests()).Single().EndedAt), Is.EqualTo((CloseRequestState.Refused, (DateTimeOffset?)Afternoon)));
    }

    [Test]
    public async Task On_the_real_calendar_a_date_that_is_due_closes_and_a_request_for_it_is_done()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt);
        await Request(First);

        await Tick();

        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That((await Requests()).Single().State, Is.EqualTo(CloseRequestState.Done));
        Assert.That(Meter.Of(BusinessDateGauge), Is.EqualTo(new[] { (BusinessDateGauge, 20270302L, "realCalendar") }));
        Assert.That(Meter.Of(DaysBehindGauge).Select(row => row.Value), Is.EqualTo(new[] { 0L }));
        Assert.That(EodLog.At(LogLevel.Warning), Is.Empty, "one day behind is what every night brings");
    }

    [Test]
    public async Task After_an_outage_one_tick_closes_each_missed_date_in_order()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt.AddDays(4).AddHours(1));

        await Tick();

        var history = await History();
        Assert.That(
            history.Select(row => (row.Date, row.State)),
            Is.EqualTo(Enumerable.Range(0, 5)
                .SelectMany(day => new[] { BusinessDateState.Open, BusinessDateState.Closing, BusinessDateState.Closed }.Select(state => (First.AddDays(day), state)))
                .Append((First.AddDays(5), BusinessDateState.Open))));
        Assert.That(Meter.Closed, Is.EqualTo(5));
        Assert.That(EodLog.At(LogLevel.Warning).Select(entry => entry.Message), Is.EqualTo(new[] { "The business date 2027-03-01 is 5 days behind the calendar date." }));
        Assert.That(Meter.Of(BusinessDateGauge).Select(row => row.Value), Is.EqualTo(new[] { 20270306L }), "once, at the end of the tick");
    }

    [Test]
    public async Task Two_workers_at_once_close_one_date_for_one_request()
    {
        await InFastForward();
        await Request(First);

        await Task.WhenAll(Tick(), Tick());

        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(Meter.Closed, Is.EqualTo(1));
    }

    [Test]
    public async Task A_close_that_does_not_get_the_lock_is_left_to_the_next_tick()
    {
        await InFastForward();
        await Request(First);
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive"))
        {
            await Tick(Short);
        }

        Assert.That(await Stands(), Is.EqualTo((First, BusinessDateState.Open)));
        Assert.That((await Requests()).Single().State, Is.EqualTo(CloseRequestState.Requested));
        Assert.That(ClosingLog.At(LogLevel.Warning).Concat<object>(EodLog.At(LogLevel.Warning)), Has.Exactly(1).Items);

        await Tick();
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
    }

    [Test]
    public async Task A_tick_that_is_to_end_begins_nothing()
    {
        await InFastForward();
        await Request(First);

        Assert.That(() => Eod().Run(new CancellationToken(canceled: true), CancellationToken.None), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(await Stands(), Is.EqualTo((First, BusinessDateState.Open)));
    }

    private Task Tick(TimeSpan? lockTimeout = null) => Eod(lockTimeout).Run(CancellationToken.None, CancellationToken.None);

    private async Task<(BusinessDate Date, BusinessDateState State)> Stands()
    {
        var current = (await Picture()).Current!;
        return (current.Date, current.State);
    }
}
