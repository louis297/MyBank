using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R15, and R24 for the counters: a step that fails, one that is told "try again later", and what is counted of the steps.</summary>
public sealed class FailingStepTests : EodFixture
{
    private const string Steps = "mybank.core.eod.steps";
    private const string Failures = "mybank.core.eod.step_failures";

    private static readonly BusinessDate Second = First.AddDays(1);

    [Test]
    public async Task A_step_that_throws_is_logged_as_an_error_with_its_exception_and_counted()
    {
        await InFastForward();

        Assert.That(await Run(First, new CountingStep(), new FailingStep()), Is.EqualTo(Stopped("fail", StoppedReason.Failed)));

        Assert.That(RunLog.At(LogLevel.Error), Has.Count.EqualTo(1));
        var entry = RunLog.At(LogLevel.Error)[0];
        Assert.That(entry.Message, Is.EqualTo("The step fail of the business date 2027-03-01 failed. The date stays closing, and the next tick takes the step up again."));
        Assert.That(entry.Exception, Is.InstanceOf<InvalidOperationException>().With.Message.EqualTo("The failing step fails."));
        Assert.That(Meter.StepsOf(Failures), Is.EqualTo(new[] { "fail" }));
        Assert.That(Meter.StepsOf(Steps), Is.EqualTo(new[] { "count" }));
    }

    [Test]
    public async Task Nothing_passes_over_a_step_that_fails_at_every_tick()
    {
        await InFastForward();
        await Request(First);
        var failing = new FailingStep();

        for (var tick = 0; tick < 3; tick++)
        {
            await Tick(failing);
        }

        await IsClosing(First);
        Assert.That(RunLog.At(LogLevel.Error), Has.Count.EqualTo(3));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("fail", (long?)null) }));
        Assert.That(Meter.Closed, Is.Zero);

        failing.Passes = true;
        await Tick(failing);
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(Meter.StepsOf(Failures), Has.Count.EqualTo(3));
    }

    /// <summary>R24: whoever has to put right what holds up the close learns which account it is, and the log learns nothing by which anyone outside the core knows it.</summary>
    [Test]
    public async Task An_exception_that_an_account_is_the_cause_of_names_its_id_and_not_its_number()
    {
        await InFastForward("NZD");
        var account = await Database.OpenAccount(await Database.OpenProduct(Nzd, clock: Clock), clock: Clock);
        var id = await Scalar(Database.Core, $"SELECT AccountId FROM core.Account WHERE AccountNumber = N'{account}'");
        await Scalar(Database.Owner, $"DELETE FROM core.AccountBalance WHERE AccountId = {id}");
        WroteWrongRows = true;
        var message = $"The account with the id {id} has no balance row.";
        await Closing().Start(First, CancellationToken.None);

        foreach (var step in new IEodStep[] { new PayInterestStep(Paying()), new AccrueInterestStep(Accruing()), new MakeDormantStep(MakingDormant()) })
        {
            await Assert.ThatAsync(
                () => step.Run(First, CancellationToken.None, CancellationToken.None), Throws.InvalidOperationException.With.Message.EqualTo(message), step.Name.Value);
        }

        Assert.That(await Run(First, new AccrueInterestStep(Accruing())), Is.EqualTo(Stopped("accrueInterest", StoppedReason.Failed)));
        Assert.That(RunLog.At(LogLevel.Error).Single().Exception, Is.InstanceOf<InvalidOperationException>().With.Message.EqualTo(message));
    }

    /// <summary>R15: the run lost the EOD lock with its connection, and another run closes the date while a step of this one is at work.</summary>
    [Test]
    public async Task A_step_that_finds_the_date_closed_by_another_run_is_no_failure()
    {
        await InFastForward("NZD");
        var step = new AccrueInterestStep(Accruing());
        var overtaken = new OvertakenStep(step, async () => Assert.That(await Run(First, step), Is.InstanceOf<EodRunOutcome.Closed>()));

        Assert.That(await Run(First, overtaken), Is.EqualTo(new EodRunOutcome.AlreadyClosed()));

        Assert.That(RunLog.Entries.Where(entry => entry.Level > LogLevel.Information).Select(entry => entry.Message), Is.Empty);
        Assert.That(RunLog.Entries[^1].Message, Is.EqualTo("The step accrueInterest found the business date 2027-03-01 closed. Another run has closed it, and this one ends."));
        Assert.That(Meter.StepsOf(Failures), Is.Empty);
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("accrueInterest", (long?)0) }));
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
    }

    [Test]
    public async Task A_step_that_is_told_to_try_again_later_is_no_failure()
    {
        await InFastForward();
        await Request(First);
        var slow = new SlowStep(times: 2);

        await Tick(slow);
        await Tick(slow);

        await IsClosing(First);
        Assert.That(RunLog.At(LogLevel.Warning).Select(entry => entry.Message), Is.EqualTo(Enumerable.Repeat(
            "The step slow of the business date 2027-03-01 was told to try again later. The next tick takes it up again.", 2)));
        Assert.That(RunLog.At(LogLevel.Error), Is.Empty);
        Assert.That(Meter.StepsOf(Failures), Is.Empty);

        await Tick(slow);
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
    }

    [Test]
    public async Task A_write_of_the_record_that_does_not_get_the_lock_is_no_failure_of_the_step()
    {
        await InFastForward();
        var counting = new CountingStep();
        HeldLock? held = null;
        counting.Meanwhile = async () => held = await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive");

        Assert.That(await Running(Short, counting).Run(First, CancellationToken.None, CancellationToken.None), Is.EqualTo(Stopped("count", StoppedReason.TryAgainLater)));

        await held!.DisposeAsync();
        await IsClosing(First);
        Assert.That(RunLog.At(LogLevel.Warning).Select(entry => entry.Message), Is.EqualTo(new[]
        {
            "The step count of the business date 2027-03-01 was told to try again later. The next tick takes it up again.",
        }));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("count", (long?)null) }));
    }

    [Test]
    public async Task Each_step_that_ended_is_counted_once_also_when_the_run_is_taken_up_again()
    {
        await InFastForward();
        var (counting, failing) = (new CountingStep(), new FailingStep());
        await Run(First, counting, failing);
        failing.Passes = true;

        await Run(First, counting, failing);

        Assert.That(Meter.StepsOf(Steps), Is.EqualTo(new[] { "count", "fail" }));
    }

    private Task Tick(params Eod.Steps.IEodStep[] steps) => Eod(null, steps).Run(CancellationToken.None, CancellationToken.None);
}
