using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Platform;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL1 R15 to R17 and R32: a close of a business date, and the business date lock. The history is checked after each test (R31).</summary>
public sealed class ClosingTests : LedgerFixture
{
    private static readonly BusinessDate Second = First.AddDays(1);
    private static readonly DateTimeOffset DueAt = new(2027, 3, 1, 11, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Patient = TimeSpan.FromSeconds(30);

    [Test]
    public void One_change_of_state_may_follow_another()
    {
        var opened = new HistoryEntry(BusinessDate.Of(2028, 2, 29), BusinessDateState.Open);

        Assert.That(opened.Next, Is.EqualTo(new HistoryEntry(BusinessDate.Of(2028, 2, 29), BusinessDateState.Closing)));
        Assert.That(opened.Next.Next, Is.EqualTo(new HistoryEntry(BusinessDate.Of(2028, 2, 29), BusinessDateState.Closed)));
        Assert.That(opened.Next.Next.Next, Is.EqualTo(new HistoryEntry(BusinessDate.Of(2028, 3, 1), BusinessDateState.Open)));
    }

    [Test]
    public async Task In_fast_forward_a_date_closes_when_someone_asks()
    {
        await InFastForward();
        Clock.Advance(TimeSpan.FromMinutes(1));
        var at = Clock.GetUtcNow();

        Assert.That(await Close(First), Is.EqualTo(new CloseOutcome.Closed(Second)));

        Assert.That(await History(), Is.EqualTo(new[]
        {
            (First, BusinessDateState.Open, Afternoon),
            (First, BusinessDateState.Closing, at),
            (First, BusinessDateState.Closed, at),
            (Second, BusinessDateState.Open, at),
        }));
        var picture = await Picture();
        Assert.That((picture.Current!.Date, picture.Current.State, picture.Current.OpenedAt, picture.IsTakingBusiness), Is.EqualTo((Second, BusinessDateState.Open, at, true)));
        Assert.That(picture.Current.First.Date, Is.EqualTo(First));
        Assert.That(ClosingLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "The business date 2027-03-01 is closing."),
            (LogLevel.Information, "The business date 2027-03-01 is closed, and 2027-03-02 is open."),
        }));
    }

    [Test]
    public async Task Ten_closes_move_the_business_date_ten_days()
    {
        await InFastForward();

        for (var days = 0; days < 10; days++)
        {
            Assert.That(await Close(First.AddDays(days)), Is.EqualTo(new CloseOutcome.Closed(First.AddDays(days + 1))));
        }

        Assert.That((await Picture()).Current!.Date, Is.EqualTo(BusinessDate.Of(2027, 3, 11)));
    }

    [Test]
    public async Task A_date_that_is_not_the_business_date_is_not_closed()
    {
        await InFastForward();
        await Close(First);
        var before = await History();

        Assert.That(await Close(First), Is.EqualTo(new CloseOutcome.AlreadyClosed()));
        Assert.That(await Close(First.AddDays(-1)), Is.EqualTo(new CloseOutcome.AlreadyClosed()));
        Assert.That(await Close(First.AddDays(4)), Is.EqualTo(new CloseOutcome.NotTheBusinessDate(Second)));
        Assert.That(await Closing().Finish(First, CancellationToken.None), Is.EqualTo(new FinishCloseOutcome.AlreadyClosed()));
        Assert.That(await Closing().Finish(First.AddDays(4), CancellationToken.None), Is.EqualTo(new FinishCloseOutcome.NotTheBusinessDate(Second)));

        Assert.That(await History(), Is.EqualTo(before));
    }

    [Test]
    public async Task A_core_that_was_never_started_closes_nothing()
    {
        await Empty();

        Assert.That(await Close(First), Is.EqualTo(new CloseOutcome.NoBusinessDate()));
        Assert.That(await Closing().Finish(First, CancellationToken.None), Is.EqualTo(new FinishCloseOutcome.NoBusinessDate()));

        Assert.That(await History(), Is.Empty);
    }

    [Test]
    public async Task A_close_that_stopped_after_its_start_is_ended_by_the_next()
    {
        await InFastForward();
        Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await Closing().Start(First, CancellationToken.None), Is.EqualTo(new StartCloseOutcome.Started()));

        var picture = await Picture();
        Assert.That(
            (picture.Current!.Date, picture.Current.State, picture.Current.ClosingSince, picture.NotTakingBusiness),
            Is.EqualTo((First, BusinessDateState.Closing, (DateTimeOffset?)Clock.GetUtcNow(), (NotTakingBusinessReason?)NotTakingBusinessReason.Closing)));
        Assert.That(await Take(), Is.EqualTo(NotTaking(NotTakingBusinessReason.Closing)));
        Assert.That(await Closing().Start(First, CancellationToken.None), Is.EqualTo(new StartCloseOutcome.AlreadyClosing()));

        Assert.That(await Close(First), Is.EqualTo(new CloseOutcome.Closed(Second)));
    }

    [Test]
    public async Task A_date_that_is_open_is_not_finished()
    {
        await InFastForward();

        Assert.That(await Closing().Finish(First, CancellationToken.None), Is.EqualTo(new FinishCloseOutcome.NotClosing()));

        Assert.That(await History(), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task On_the_real_calendar_a_date_closes_from_the_instant_it_is_due()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt.AddSeconds(-1));
        Assert.That(await Close(First), Is.EqualTo(new CloseOutcome.NotDue()));
        Assert.That(await History(), Has.Count.EqualTo(1));

        Clock.SetUtcNow(DueAt);
        Assert.That(await Close(First), Is.EqualTo(new CloseOutcome.Closed(Second)));
        Assert.That(await Close(Second), Is.EqualTo(new CloseOutcome.NotDue()));
    }

    [Test]
    public async Task Of_two_closes_at_once_one_closes_the_date()
    {
        await InFastForward();

        var outcomes = await Task.WhenAll(Close(First), Close(First));

        Assert.That(outcomes, Is.EquivalentTo(new CloseOutcome[] { new CloseOutcome.Closed(Second), new CloseOutcome.AlreadyClosed() }));
        Assert.That((await History()).Select(row => (row.Date, row.State)), Is.EqualTo(new[]
        {
            (First, BusinessDateState.Open), (First, BusinessDateState.Closing), (First, BusinessDateState.Closed), (Second, BusinessDateState.Open),
        }));
    }

    [Test]
    public async Task A_close_waits_for_a_change_in_flight_and_a_change_that_arrives_meanwhile_is_refused()
    {
        await InFastForward();
        await using var inFlight = HeldChange();
        Assert.That(await inFlight.Gave(), Is.EqualTo(new TakeBusinessDateOutcome.Taken(First, First)));

        var start = Closing(Patient).Start(First, CancellationToken.None);
        await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
        Assert.That((await Picture()).Current!.State, Is.EqualTo(BusinessDateState.Open));

        var meanwhile = Take(Patient);
        await Locks.UntilWaiting(Database, BusinessDateLock.Name, 2);
        Assert.That((start.IsCompleted, meanwhile.IsCompleted), Is.EqualTo((false, false)));

        await inFlight.End();
        Assert.That(await start, Is.EqualTo(new StartCloseOutcome.Started()));
        Assert.That(await meanwhile, Is.EqualTo(NotTaking(NotTakingBusinessReason.Closing)));
    }

    [Test]
    public async Task A_close_that_does_not_get_the_lock_is_to_be_tried_again_later()
    {
        await InFastForward();
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Shared"))
        {
            Assert.That(await Closing(Short).Close(First, CancellationToken.None), Is.EqualTo(new CloseOutcome.TryAgainLater()));
            Assert.That(await Closing(Short).Finish(First, CancellationToken.None), Is.EqualTo(new FinishCloseOutcome.TryAgainLater()));
        }

        Assert.That((await Picture()).Current!.State, Is.EqualTo(BusinessDateState.Open));
        Assert.That(ClosingLog.Entries.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Warning }));
        Assert.That(ClosingLog.Entries[0].Message, Does.Contain("2027-03-01"));
    }

    private static UseCaseOutcome<TakeBusinessDateOutcome> NotTaking(NotTakingBusinessReason reason) =>
        new UseCaseOutcome<TakeBusinessDateOutcome>.Done(new TakeBusinessDateOutcome.NotTakingBusiness(reason, First));
}
