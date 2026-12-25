using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Chart;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R22 and R23: the read of a run, and what a read of the books may rely on while a date is closing.</summary>
public sealed class RunReadingTests : EodFixture
{
    private static readonly BusinessDate Second = First.AddDays(1);

    [Test]
    public async Task A_date_that_is_open_has_no_step()
    {
        await InFastForward();

        AssertRun(await Read(First), new RunReport(First, RunState.NotBegun, null, null, []));
    }

    [Test]
    public async Task A_date_that_the_core_neither_has_nor_has_had_is_unknown()
    {
        await InFastForward();

        Assert.That(await Read(Second), Is.Null);
        Assert.That(await Read(First.AddDays(-1)), Is.Null);
    }

    [Test]
    public async Task With_no_business_date_every_date_is_unknown()
    {
        await Empty();

        Assert.That(await Read(First), Is.Null);
    }

    [Test]
    public async Task A_run_that_stopped_is_under_way_with_what_ended_and_what_began()
    {
        await InFastForward("NZD");
        var (counting, posting, failing) = (new CountingStep(), await Posting(), new FailingStep());
        counting.Meanwhile = Later;
        posting.AfterTheLastPage = Later;

        Assert.That(await Run(First, counting, posting, failing), Is.EqualTo(Stopped("fail", StoppedReason.Failed)));

        AssertRun(await Read(First, counting, posting, failing), new RunReport(First, RunState.UnderWay, At(0), null,
        [
            Ended("count", At(0), At(1), 7),
            Ended("post", At(1), At(2), 3),
            new StepReport(StepName.Of("fail"), StepState.Begun, At(2), null, null),
        ]));
    }

    [Test]
    public async Task The_steps_of_the_list_that_have_not_begun_come_after_those_that_have()
    {
        await InFastForward("NZD");
        var (counting, posting, after) = (new CountingStep(), await Posting(), new CountingStep("after"));
        posting.Waits = new WaitingPage(1);
        var run = Run(First, counting, posting, after);
        await posting.Waits.Came;

        var read = await Read(First, counting, posting, after);

        posting.Waits.GoOn();
        Assert.That(await run, Is.EqualTo(Closed(Second)));
        AssertRun(read, new RunReport(First, RunState.UnderWay, At(0), null,
        [
            Ended("count", At(0), At(0), 7),
            new StepReport(StepName.Of("post"), StepState.Begun, At(0), null, null),
            new StepReport(StepName.Of("after"), StepState.NotBegun, null, null, null),
        ]));
    }

    [Test]
    public async Task A_date_that_is_closed_has_the_steps_of_its_run_and_not_those_of_the_list_of_today()
    {
        await InFastForward("NZD");
        var (counting, posting) = (new CountingStep { Meanwhile = Later }, await Posting());
        posting.AfterTheLastPage = Later;
        await Run(First, counting, posting);

        AssertRun(
            await Read(First, new CountingStep("another")),
            new RunReport(First, RunState.Ended, At(0), At(2), [Ended("count", At(0), At(1), 7), Ended("post", At(1), At(2), 3)]));
    }

    [Test]
    public async Task A_date_that_closed_without_a_run_has_no_step()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);
        await Closing().Finish(First, CancellationToken.None);

        AssertRun(await Read(First, new CountingStep()), new RunReport(First, RunState.Ended, At(0), At(0), []));
    }

    [Test]
    public async Task It_waits_for_no_lock_on_the_business_date()
    {
        await InFastForward();
        await using var held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");

        Assert.That(await Read(First).WaitAsync(TimeSpan.FromSeconds(5)), Is.Not.Null);
    }

    [Test]
    public async Task The_past_is_not_touched_by_a_run_and_a_page_is_seen_whole()
    {
        await InFastForward("NZD");
        var posting = await Posting();
        await Run(First, posting);
        var past = await Past(posting.Debited);
        posting.Waits = new WaitingPage(2);
        var run = Run(Second, posting);
        await posting.Waits.Came;

        Assert.That(await Past(posting.Debited), Is.EqualTo(past), "while the next date is closing");
        var now = await TrialBalances.AsTheBooksStand(CancellationToken.None);
        Assert.That(now.IsBalanced, Is.True);
        Assert.That(await PostedFor(Second), Is.EqualTo(new BusinessDate?[] { Second, null, null }));
        Assert.That(DebitsOf(now), Is.EqualTo("7.00"), "the 6.00 of the first date, and the first page of the second");

        posting.Waits.GoOn();
        Assert.That(await run, Is.EqualTo(Closed(Day(3))));
        Assert.That(await Past(posting.Debited), Is.EqualTo(past), "once the next date is closed");
    }

    private TrialBalanceReading TrialBalances => new(Transactions());

    /// <summary>The figures of the books at the close of the first date: of the trial balance, and of one GL account.</summary>
    private async Task<string> Past(GlAccountNumber account)
    {
        var closed = (TrialBalanceAnswer.Found)await TrialBalances.AtTheCloseOf(First, CancellationToken.None);
        return $"{closed.TrialBalance.IsBalanced} {DebitsOf(closed.TrialBalance)} {await Stood(First, account)}";
    }

    private static string DebitsOf(TrialBalance balance) => balance.Currencies.Single().Debits.ToString();

    private Task<RunReport?> Read(BusinessDate date, params Eod.Steps.IEodStep[] steps) => RunReading(steps).Read(date, CancellationToken.None);

    private static void AssertRun(RunReport? run, RunReport expected)
    {
        Assert.That(run, Is.Not.Null);
        Assert.That(run!.Steps, Is.EqualTo(expected.Steps));
        Assert.That(run with { Steps = expected.Steps }, Is.EqualTo(expected));
    }

    private static StepReport Ended(string step, DateTimeOffset begunAt, DateTimeOffset endedAt, long count) =>
        new(StepName.Of(step), StepState.Ended, begunAt, endedAt, StepCount.Of(count));

    /// <summary>So many minutes after the test began.</summary>
    private static DateTimeOffset At(int minutes) => Afternoon.AddMinutes(minutes);

    private Task Later()
    {
        Clock.Advance(TimeSpan.FromMinutes(1));
        return Task.CompletedTask;
    }
}
