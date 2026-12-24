using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Platform;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL1 R9, R13 and R14: taking the business date, and the picture.</summary>
public sealed class TakingTests : LedgerFixture
{
    private static readonly DateTimeOffset DueAt = new(2027, 3, 1, 11, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task In_fast_forward_a_use_case_is_given_the_business_date_whatever_the_clock_says()
    {
        await InFastForward();
        Clock.Advance(TimeSpan.FromDays(400));

        Assert.That(await Take(), Is.EqualTo(Taken(First)));

        var picture = await Picture();
        Assert.That(picture, Is.EqualTo(new BusinessDatePicture(
            new CurrentBusinessDate(First, BusinessDateState.Open, Afternoon, null, new FirstBusinessDateSet(First, CalendarMode.FastForward, "test-fixture", Afternoon), null),
            NotTakingBusiness: null)));
        Assert.That(picture.IsTakingBusiness, Is.True);
    }

    [Test]
    public async Task A_core_that_was_never_started_takes_no_business()
    {
        await Empty();

        Assert.That(await Take(), Is.EqualTo(NotTaking(NotTakingBusinessReason.NoBusinessDate, null)));

        var picture = await Picture();
        Assert.That(picture, Is.EqualTo(new BusinessDatePicture(null, NotTakingBusinessReason.NoBusinessDate)));
        Assert.That(picture.IsTakingBusiness, Is.False);
    }

    [Test]
    public async Task On_the_real_calendar_no_business_is_taken_from_the_instant_the_date_is_due()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt.AddSeconds(-1));

        Assert.That(await Take(), Is.EqualTo(Taken(First)));
        Assert.That((await Picture()).Current!.Calendar, Is.EqualTo(new CalendarPosition(IsDue: false, DueAt, DaysBehind: 0)));

        Clock.SetUtcNow(DueAt);
        Assert.That(await Take(), Is.EqualTo(NotTaking(NotTakingBusinessReason.Due, First)));
        Assert.That((await Picture()).NotTakingBusiness, Is.EqualTo(NotTakingBusinessReason.Due));

        Clock.SetUtcNow(DueAt.AddDays(2).AddMinutes(1));
        var picture = await Picture();
        Assert.That(picture.Current!.Calendar, Is.EqualTo(new CalendarPosition(IsDue: true, DueAt, DaysBehind: 3)));
        Assert.That(picture.Current.First.Mode, Is.EqualTo(CalendarMode.RealCalendar));
    }

    [Test]
    public async Task Changes_share_the_business_date_lock()
    {
        await InFastForward();
        await using var one = HeldChange();
        await using var other = HeldChange();

        Assert.That(new[] { await one.Gave(), await other.Gave() }, Is.All.EqualTo(new TakeBusinessDateOutcome.Taken(First, First)));

        Assert.That(await Locks.Waiting(Database, BusinessDateLock.Name), Is.Zero);
    }

    [Test]
    public async Task A_change_that_does_not_get_the_lock_is_to_be_tried_again_later()
    {
        await InFastForward();
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");
        var runs = 0;

        var outcome = await Transactions(Short).Run(
            (transaction, token) =>
            {
                runs++;
                return Taking.Take(transaction, token);
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<TakeBusinessDateOutcome>.TryAgainLater()));
        Assert.That(runs, Is.EqualTo(3));

        // A read takes no lock.
        Assert.That((await Picture()).Current!.Date, Is.EqualTo(First));
    }

    /// <summary>ADR 0003 point 22: no caller says which date it books on.</summary>
    [Test]
    public void Taking_the_business_date_is_given_no_date()
    {
        var parameters = typeof(BusinessDateTaking).GetMethods().Where(method => method.DeclaringType == typeof(BusinessDateTaking)).SelectMany(method => method.GetParameters());

        Assert.That(parameters.Select(parameter => parameter.ParameterType), Is.EquivalentTo(new[] { typeof(ModuleTransaction), typeof(CancellationToken) }));
    }

    private static UseCaseOutcome<TakeBusinessDateOutcome> Taken(BusinessDate date) =>
        new UseCaseOutcome<TakeBusinessDateOutcome>.Done(new TakeBusinessDateOutcome.Taken(date, First));

    private static UseCaseOutcome<TakeBusinessDateOutcome> NotTaking(NotTakingBusinessReason reason, BusinessDate? date) =>
        new UseCaseOutcome<TakeBusinessDateOutcome>.Done(new TakeBusinessDateOutcome.NotTakingBusiness(reason, date));
}
