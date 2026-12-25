using System.Reflection;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Platform;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>PE3 R5: taking the closing date, which is how EOD writes on a date that is closing.</summary>
public sealed class ClosingDateTests : LedgerFixture
{
    private static readonly BusinessDate Second = First.AddDays(1);
    private static readonly DateTimeOffset DueAt = new(2027, 3, 1, 11, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task A_date_is_taken_from_the_start_of_its_close_until_its_finish_and_at_no_other_time()
    {
        await InFastForward();
        Assert.That(await TakeClosing(First), Is.EqualTo(NotClosing(NotClosingReason.Open)));

        await Closing().Start(First, CancellationToken.None);
        Assert.That(await TakeClosing(First), Is.EqualTo(Taken(First)));
        Assert.That(await TakeClosing(Second), Is.EqualTo(NotClosing(NotClosingReason.NotReached)));
        Assert.That(await TakeClosing(First.AddDays(-1)), Is.EqualTo(NotClosing(NotClosingReason.Closed)));

        await Closing().Finish(First, CancellationToken.None);
        Assert.That(await TakeClosing(First), Is.EqualTo(NotClosing(NotClosingReason.Closed)));
        Assert.That(await TakeClosing(Second), Is.EqualTo(NotClosing(NotClosingReason.Open)));
    }

    [Test]
    public async Task The_first_business_date_is_given_with_a_later_date()
    {
        await InFastForward();
        await OnDay(3);
        await Closing().Start(Day(3), CancellationToken.None);

        Assert.That(await TakeClosing(Day(3)), Is.EqualTo(new TakeClosingDateOutcome.Taken(Day(3), First)));
    }

    [Test]
    public async Task A_core_that_was_never_started_has_no_date_that_is_closing()
    {
        await Empty();

        Assert.That(await TakeClosing(First), Is.EqualTo(NotClosing(NotClosingReason.NoBusinessDate)));
    }

    [Test]
    public async Task While_the_date_is_closing_no_other_use_case_takes_business()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);

        Assert.That(await TakeClosing(First), Is.EqualTo(Taken(First)));

        Assert.That(
            await Take(),
            Is.EqualTo(new UseCaseOutcome<TakeBusinessDateOutcome>.Done(new TakeBusinessDateOutcome.NotTakingBusiness(NotTakingBusinessReason.Closing, First))));
    }

    /// <summary>Whether the date was due was decided when its close started, so the operation is given no clock and no calendar.</summary>
    [Test]
    public async Task On_the_real_calendar_it_reads_no_clock()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt);
        await Closing().Start(First, CancellationToken.None);
        Clock.Advance(TimeSpan.FromDays(7));

        Assert.That(await TakeClosing(First), Is.EqualTo(Taken(First)));

        Assert.That(
            typeof(ClosingDateTaking).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Single().GetParameters().Select(parameter => parameter.ParameterType),
            Is.EqualTo(new[] { typeof(ModuleTransaction), typeof(BusinessDate), typeof(CancellationToken) }));
    }

    [Test]
    public async Task The_finish_waits_for_a_transaction_that_took_the_closing_date()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);
        await using var step = Held();
        Assert.That(await step.Gave(), Is.EqualTo(Taken(First)));

        var finish = Closing(TimeSpan.FromSeconds(30)).Finish(First, CancellationToken.None);
        await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
        Assert.That(finish.IsCompleted, Is.False);

        await step.End();
        Assert.That(await finish, Is.EqualTo(new FinishCloseOutcome.Closed(Second)));
    }

    [Test]
    public async Task Two_transactions_take_it_at_once()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);
        await using var one = Held();
        await using var other = Held();

        Assert.That(new[] { await one.Gave(), await other.Gave() }, Is.All.EqualTo(Taken(First)));

        Assert.That(await Locks.Waiting(Database, BusinessDateLock.Name), Is.Zero);
    }

    [Test]
    public async Task A_use_case_that_does_not_get_the_lock_is_to_be_tried_again_later()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");
        var runs = 0;

        var outcome = await Transactions(Short).Run(
            (transaction, token) =>
            {
                runs++;
                return ClosingDateTaking.Take(transaction, First, token);
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<TakeClosingDateOutcome>.TryAgainLater()));
        Assert.That(runs, Is.EqualTo(3));
    }

    private async Task<TakeClosingDateOutcome> TakeClosing(BusinessDate date)
    {
        var run = await Transactions().Run((transaction, token) => ClosingDateTaking.Take(transaction, date, token), CancellationToken.None);
        Assert.That(run, Is.InstanceOf<UseCaseOutcome<TakeClosingDateOutcome>.Done>());
        return ((UseCaseOutcome<TakeClosingDateOutcome>.Done)run).Value;
    }

    /// <summary>A transaction of a step that has taken the closing date, and is held open by the test.</summary>
    private HeldUseCase<TakeClosingDateOutcome> Held() =>
        new(Transactions(TimeSpan.FromSeconds(30)), (transaction, token) => ClosingDateTaking.Take(transaction, First, token));

    private static TakeClosingDateOutcome Taken(BusinessDate date) => new TakeClosingDateOutcome.Taken(date, First);

    private static TakeClosingDateOutcome NotClosing(NotClosingReason reason) => new TakeClosingDateOutcome.NotClosing(reason);
}
