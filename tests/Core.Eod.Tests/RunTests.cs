using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R12 to R14, and R24 for what a run logs: a run of EOD, and a run that is taken up again.</summary>
public sealed class RunTests : EodFixture
{
    private static readonly BusinessDate Second = First.AddDays(1);
    private static readonly DateTimeOffset DueAt = new(2027, 3, 1, 11, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task A_run_starts_the_close_takes_each_step_in_order_and_finishes()
    {
        await InFastForward("NZD");
        var (counting, posting) = (new CountingStep(), await Posting());

        Assert.That(await Run(First, counting, posting), Is.EqualTo(Closed(Second)));

        Assert.That(await Recorded(), Is.EqualTo(new[]
        {
            new RecordedStep(First, "count", Afternoon, 7, Afternoon),
            new RecordedStep(First, "post", Afternoon, 3, Afternoon),
        }));
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, First, First }));
        Assert.That((await History()).Select(row => (row.Date, row.State)), Is.EqualTo(new[]
        {
            (First, BusinessDateState.Open), (First, BusinessDateState.Closing), (First, BusinessDateState.Closed), (Second, BusinessDateState.Open),
        }));
        Assert.That(RunLog.Entries.Select(entry => (entry.Level, entry.Message)), Is.EqualTo(new[]
        {
            (LogLevel.Information, "The step count of the business date 2027-03-01 has begun."),
            (LogLevel.Information, "The step count of the business date 2027-03-01 has ended, with the count 7."),
            (LogLevel.Information, "The step post of the business date 2027-03-01 has begun."),
            (LogLevel.Information, "The step post of the business date 2027-03-01 has ended, with the count 3."),
        }));
    }

    [Test]
    public async Task With_no_step_a_run_is_the_start_and_the_finish()
    {
        await InFastForward();

        Assert.That(await Run(First), Is.EqualTo(Closed(Second)));

        Assert.That(await Recorded(), Is.Empty);
    }

    [Test]
    public async Task A_date_that_is_not_the_business_date_gets_no_run()
    {
        await InFastForward();
        var counting = new CountingStep();
        await Run(First, counting);

        Assert.That(await Run(First, counting), Is.EqualTo(new EodRunOutcome.AlreadyClosed()));
        Assert.That(await Run(Day(5), counting), Is.EqualTo(new EodRunOutcome.NotTheBusinessDate(Second)));

        Assert.That(counting.Runs, Is.EqualTo(new[] { First }));
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
    }

    [Test]
    public async Task A_core_that_was_never_started_gets_no_run()
    {
        await Empty();
        var counting = new CountingStep();

        Assert.That(await Run(First, counting), Is.EqualTo(new EodRunOutcome.NoBusinessDate()));

        Assert.That(counting.Runs, Is.Empty);
    }

    [Test]
    public async Task On_the_real_calendar_a_run_is_made_when_the_date_is_due_and_not_before()
    {
        await OnTheRealCalendar();
        Assert.That(await Run(First, new CountingStep()), Is.EqualTo(new EodRunOutcome.NotDue()));
        Assert.That(await Recorded(), Is.Empty);
        Assert.That(await Stands(), Is.EqualTo((First, BusinessDateState.Open)));

        Clock.SetUtcNow(DueAt);
        Assert.That(await Run(First, new CountingStep()), Is.EqualTo(Closed(Second)));
    }

    [Test]
    public async Task A_step_that_has_ended_is_not_begun_again_and_one_that_did_not_end_is_taken_up()
    {
        await InFastForward("NZD");
        var (counting, posting) = (new CountingStep(), await Posting());
        posting.ThrowsBefore = _ => 1;

        Assert.That(await Run(First, counting, posting), Is.EqualTo(Stopped("post", StoppedReason.Failed)));

        await IsClosing(First);
        var stopped = await Recorded();
        Assert.That(stopped.Select(row => (row.Step, row.Counted)), Is.EqualTo(new[] { ("count", (long?)7), ("post", null) }));

        posting.ThrowsBefore = _ => null;
        Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.That(await Run(First, counting, posting), Is.EqualTo(Closed(Second)));

        Assert.That(counting.Runs, Has.Count.EqualTo(1));
        Assert.That(await Recorded(), Is.EqualTo(new[] { stopped[0], stopped[1] with { Counted = 3, EndedAt = Clock.GetUtcNow() } }));
        Assert.That(RunLog.At(LogLevel.Information).Select(entry => entry.Message).TakeLast(2), Is.EqualTo(new[]
        {
            "The step post of the business date 2027-03-01 is taken up again.",
            "The step post of the business date 2027-03-01 has ended, with the count 3.",
        }));
    }

    /// <summary>The places of the table "A run that stops". The posting step has the same work done after each, and once.</summary>
    [TestCase("after the start", 0)]
    [TestCase("after a step began", 0)]
    [TestCase("before page 1", 0)]
    [TestCase("before page 2", 1)]
    [TestCase("before page 3", 2)]
    [TestCase("after page 3", 3)]
    [TestCase("before the finish", 3)]
    public async Task A_run_that_stopped_at_any_place_is_ended_by_the_next_as_if_it_had_not_stopped(string place, int posted)
    {
        await InFastForward("NZD");
        var (counting, posting) = (new CountingStep(), await Posting());

        await StopAt(place, counting, posting);

        await IsClosing(First);
        Assert.That((await PostedFor(First)).Count(date => date is not null), Is.EqualTo(posted));
        (string, long?)[] stopped = place switch
        {
            "after the start" => [],
            "after a step began" => [("count", null)],
            "before the finish" => [("count", 7), ("post", 3)],
            _ => [("count", 7), ("post", null)],
        };
        Assert.That(await RecordedOf(First), Is.EqualTo(stopped));

        posting.ThrowsBefore = _ => null;
        (posting.EndsNot, posting.AfterTheLastPage) = (false, null);
        Assert.That(await Run(First, counting, posting), Is.EqualTo(Closed(Second)));

        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, First, First }));
        Assert.That(await LinesAgainst(posting.Debited), Is.EqualTo(3));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("count", (long?)7), ("post", 3) }));
    }

    [Test]
    public async Task The_finish_waits_for_every_step()
    {
        await InFastForward("NZD");
        var (counting, posting, failing) = (new CountingStep(), await Posting(), new FailingStep());

        Assert.That(await Run(First, counting, posting, failing), Is.EqualTo(Stopped("fail", StoppedReason.Failed)));

        await IsClosing(First);
        Assert.That((await History()).Select(row => row.State), Has.None.EqualTo(BusinessDateState.Closed));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("count", (long?)7), ("post", 3), ("fail", null) }));

        failing.Passes = true;
        Assert.That(await Run(First, counting, posting, failing), Is.EqualTo(Closed(Second)));
    }

    /// <summary>The build that began the step was replaced by one that does not have it, as when a build is rolled back.</summary>
    [Test]
    public async Task A_step_that_another_build_left_halfway_keeps_the_date_closing()
    {
        await InFastForward();
        var (counting, failing) = (new CountingStep(), new FailingStep());
        Assert.That(await Run(First, counting, failing), Is.EqualTo(Stopped("fail", StoppedReason.Failed)));

        Assert.That(await Run(First, counting), Is.EqualTo(Stopped("fail", StoppedReason.RecordDiffers)));
        Assert.That(await Run(First, counting), Is.EqualTo(Stopped("fail", StoppedReason.RecordDiffers)), "and the next tick finds the same");

        await IsClosing(First);
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("count", (long?)7), ("fail", null) }));
        Assert.That(RunLog.At(LogLevel.Error).Skip(1).Select(entry => entry.Message), Is.EqualTo(Enumerable.Repeat(
            "The run of the business date 2027-03-01 does not go on: the step fail began for it, has not ended, and is not in the step list of this build. " +
            "The date stays closing until a build that has the step has ended it.", 2)));
        Assert.That(Meter.StepsOf(EodRunning.FailuresCounter), Is.EqualTo(new[] { "fail" }), "the failure of the step alone");

        failing.Passes = true;
        Assert.That(await Run(First, counting, failing), Is.EqualTo(Closed(Second)));
        Assert.That(counting.Runs, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task A_step_that_a_build_puts_before_one_that_began_is_not_run_after_it()
    {
        await InFastForward("NZD");
        var (counting, posting, failing) = (new CountingStep(), await Posting(), new FailingStep());
        Assert.That(await Run(First, posting, failing), Is.EqualTo(Stopped("fail", StoppedReason.Failed)));

        Assert.That(await Run(First, counting, posting, failing), Is.EqualTo(Stopped("count", StoppedReason.RecordDiffers)));
        Assert.That(await Run(First, posting, counting, failing), Is.EqualTo(Stopped("count", StoppedReason.RecordDiffers)));
        Assert.That(await Run(First, failing, posting), Is.EqualTo(Stopped("fail", StoppedReason.RecordDiffers)), "the same steps in another order");

        await IsClosing(First);
        Assert.That(counting.Runs, Is.Empty);
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("post", (long?)3), ("fail", null) }));
        Assert.That(RunLog.At(LogLevel.Error)[1].Message, Is.EqualTo(
            "The run of the business date 2027-03-01 does not go on: the step count is in the step list of this build before a step that began for the date, and did not begin before that one. " +
            "The date stays closing until a build whose step list goes with the record closes it."));

        failing.Passes = true;
        Assert.That(await Run(First, posting, failing), Is.EqualTo(Closed(Second)));
    }

    [Test]
    public async Task A_build_without_a_step_that_ended_and_one_with_a_step_after_those_that_began_close_the_date()
    {
        await InFastForward("NZD");
        var (counting, posting, failing) = (new CountingStep(), await Posting(), new FailingStep());
        await Run(First, counting, posting, failing);
        failing.Passes = true;

        Assert.That(await Run(First, counting, failing), Is.EqualTo(Closed(Second)), "the step that is gone had ended");

        failing.Passes = false;
        await Run(Second, counting, failing);
        failing.Passes = true;
        Assert.That(await Run(Second, counting, failing, posting), Is.EqualTo(Closed(Second.AddDays(1))), "the new step has its turn after those that began");
        Assert.That(await RecordedOf(Second), Is.EqualTo(new[] { ("count", (long?)7), ("fail", 0), ("post", 3) }));
    }

    /// <summary>The other build no longer has the EOD lock, or this one has not.</summary>
    [Test]
    public async Task A_step_that_another_build_begins_meanwhile_holds_up_the_finish()
    {
        await InFastForward();
        var counting = new CountingStep();
        counting.Meanwhile = async () => await RunRecord().Begin(First, StepName.Of("other"), CancellationToken.None);

        Assert.That(await Run(First, counting), Is.EqualTo(Stopped("other", StoppedReason.RecordDiffers)));

        await IsClosing(First);
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("count", (long?)7), ("other", null) }));
    }

    [Test]
    public async Task A_run_that_another_has_overtaken_books_nothing_on_the_day_after()
    {
        await InFastForward("NZD");
        var posting = await Posting();
        posting.Waits = new WaitingPage(2);

        var overtaken = Run(First, posting);
        await posting.Waits.Came;
        Assert.That(await Run(First, posting), Is.EqualTo(Closed(Second)));
        posting.Waits.GoOn();

        Assert.That(await overtaken, Is.EqualTo(new EodRunOutcome.AlreadyClosed()));
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, First, First }));
        Assert.That(await LinesAgainst(posting.Debited), Is.EqualTo(3));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("post", (long?)3) }));
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
    }

    [Test]
    public async Task Two_runs_at_once_close_the_date_once()
    {
        await InFastForward("NZD");
        var posting = await Posting();

        var outcomes = await MeetingClock.Both(() => Run(First, posting), () => Run(First, posting));

        Assert.That(outcomes.Count(outcome => outcome is EodRunOutcome.Closed), Is.EqualTo(1));
        Assert.That(outcomes, Has.All.InstanceOf<EodRunOutcome.Closed>().Or.InstanceOf<EodRunOutcome.AlreadyClosed>().Or.InstanceOf<EodRunOutcome.Stopped>());
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, First, First }));
        Assert.That(await LinesAgainst(posting.Debited), Is.EqualTo(3));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("post", (long?)3) }));
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
    }

    [Test]
    public async Task The_record_is_written_for_a_date_that_is_closing_and_for_no_other()
    {
        await InFastForward();
        var (record, one) = (RunRecord(), StepName.Of("one"));
        Assert.That(await record.Begin(First, one, CancellationToken.None), Is.EqualTo(new RecordStepOutcome.NotClosing(NotClosingReason.Open)));

        await Closing().Start(First, CancellationToken.None);
        Assert.That(await record.Begin(First, one, CancellationToken.None), Is.EqualTo(new RecordStepOutcome.Recorded()));
        Assert.That(await record.Begin(First, one, CancellationToken.None), Is.EqualTo(new RecordStepOutcome.AlreadyRecorded()));

        await Closing().Finish(First, CancellationToken.None);
        Assert.That(await record.Begin(First, StepName.Of("two"), CancellationToken.None), Is.EqualTo(new RecordStepOutcome.NotClosing(NotClosingReason.Closed)));
        Assert.That(await record.End(First, one, StepCount.Of(1), CancellationToken.None), Is.EqualTo(new RecordStepOutcome.NotClosing(NotClosingReason.Closed)));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("one", (long?)null) }));
        WrongWithTheRuns = ["the step one of 2027-03-01: it began and did not end, and the date is closed."];
    }

    [Test]
    public async Task A_run_that_finds_the_date_finished_by_another_answers_already_closed()
    {
        await InFastForward();
        var (finishing, after) = (new CountingStep("finish"), new CountingStep());
        finishing.Meanwhile = () => Closing().Finish(First, CancellationToken.None);

        Assert.That(await Run(First, finishing, after), Is.EqualTo(new EodRunOutcome.AlreadyClosed()));

        Assert.That(after.Runs, Is.Empty);
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("finish", (long?)null) }));
        WrongWithTheRuns = ["the step finish of 2027-03-01: it began and did not end, and the date is closed."];
    }

    [Test]
    public async Task A_run_whose_start_does_not_get_the_lock_changes_nothing()
    {
        await InFastForward();
        var counting = new CountingStep();
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Shared"))
        {
            Assert.That(await Running(Short, counting).Run(First, CancellationToken.None, CancellationToken.None), Is.EqualTo(new EodRunOutcome.TryAgainLater()));
        }

        Assert.That(counting.Runs, Is.Empty);
        Assert.That(await Stands(), Is.EqualTo((First, BusinessDateState.Open)));
        Assert.That(RunLog.At(LogLevel.Warning).Select(entry => entry.Message), Is.EqualTo(new[]
        {
            "The business date 2027-03-01 could not be closed now: the store did not grant its locks three times.",
        }));
    }

    /// <summary>Makes the first run stop at the place, by the steps or by the ledger's own start.</summary>
    private async Task StopAt(string place, CountingStep counting, PostingStep posting)
    {
        switch (place)
        {
            case "after the start":
                await Closing().Start(First, CancellationToken.None);
                break;
            case "after a step began":
                using (var cutOff = new CancellationTokenSource())
                {
                    counting.Meanwhile = cutOff.CancelAsync;
                    await Assert.CatchAsync<OperationCanceledException>(() => Running(null, counting, posting).Run(First, cutOff.Token, cutOff.Token));
                    counting.Meanwhile = null;
                }

                break;
            case "after page 3":
                posting.EndsNot = true;
                Assert.That(await Run(First, counting, posting), Is.EqualTo(Stopped("post", StoppedReason.TryAgainLater)));
                break;
            case "before the finish":
                HeldLock? held = null;
                posting.AfterTheLastPage = async () => held = await HeldLock.Take(Database, BusinessDateLock.Name, "Shared");
                Assert.That(await Running(Short, counting, posting).Run(First, CancellationToken.None, CancellationToken.None), Is.EqualTo(new EodRunOutcome.TryAgainLater()));
                await held!.DisposeAsync();
                break;
            default:
                posting.ThrowsBefore = _ => place[^1] - '0';
                Assert.That(await Run(First, counting, posting), Is.EqualTo(Stopped("post", StoppedReason.Failed)));
                break;
        }
    }
}
