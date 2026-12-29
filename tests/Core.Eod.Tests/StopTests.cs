using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R18: a run that is asked to stop. What the worker does with a stop of its host is in <see cref="EodWorkerTests"/>.</summary>
public sealed class StopTests : EodFixture
{
    [Test]
    public async Task Asked_to_stop_a_run_begins_no_further_step()
    {
        await InFastForward("NZD");
        using var stop = new CancellationTokenSource();
        var (counting, posting) = (new CountingStep(), await Posting());
        counting.Meanwhile = stop.CancelAsync;

        Assert.That(await Running(null, counting, posting).Run(First, stop.Token, CancellationToken.None), Is.EqualTo(Stopped("post", StoppedReason.StopAsked)));

        await IsClosing(First);
        Assert.That(posting.Runs, Is.Empty);
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("count", (long?)7) }));
        Assert.That(RunLog.Entries.Select(entry => entry.Level), Has.None.GreaterThan(LogLevel.Information));
    }

    [Test]
    public async Task Asked_to_stop_a_step_brings_its_page_to_an_end_and_begins_no_other()
    {
        await InFastForward("NZD");
        using var stop = new CancellationTokenSource();
        var posting = await Posting();
        posting.Waits = new WaitingPage(2);

        var run = Running(null, posting).Run(First, stop.Token, CancellationToken.None);
        await posting.Waits.Came;
        await stop.CancelAsync();
        posting.Waits.GoOn();

        Assert.That(await run, Is.EqualTo(Stopped("post", StoppedReason.StopAsked)));
        await IsClosing(First);
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, First, null }));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("post", (long?)null) }));
        Assert.That(RunLog.Entries.Select(entry => entry.Level), Has.None.GreaterThan(LogLevel.Information));
    }

    /// <summary>The driver ends a statement that is cut off with an error of its own, and not with a cancellation. When it does the latter, R18 is to be looked at again.</summary>
    [Test]
    public async Task A_statement_that_the_stop_cuts_off_is_a_failure_of_its_step_and_the_next_run_goes_on()
    {
        await InFastForward("NZD");
        using var stop = new CancellationTokenSource();
        using var cutOff = new CancellationTokenSource();
        var posting = await Posting(TimeSpan.FromSeconds(30));
        posting.Waits = new WaitingPage(2);
        var run = Running(null, posting).Run(First, stop.Token, cutOff.Token);
        await posting.Waits.Came;

        // Page 2 waits in its first statement, which takes the closing date, and is cut off there.
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Exclusive"))
        {
            posting.Waits.GoOn();
            await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
            await stop.CancelAsync();
            await cutOff.CancelAsync();
            Assert.That(await run.WaitAsync(TimeSpan.FromSeconds(20)), Is.EqualTo(Stopped("post", StoppedReason.Failed)));
        }

        Assert.That(RunLog.At(LogLevel.Error).Single().Exception, Is.InstanceOf<SqlException>());
        Assert.That(Meter.StepsOf("mybank.core.eod.step_failures"), Is.EqualTo(new[] { "post" }));
        await IsClosing(First);
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, null, null }));

        Assert.That(await Run(First, posting), Is.EqualTo(Closed(Day(2))));
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, First, First }));
        Assert.That(await LinesAgainst(posting.Debited), Is.EqualTo(3));
    }

    [Test]
    public async Task Asked_to_stop_when_every_step_has_ended_a_run_still_finishes_the_date()
    {
        await InFastForward();
        using var stop = new CancellationTokenSource();
        var counting = new CountingStep { Meanwhile = stop.CancelAsync };

        Assert.That(await Running(null, counting).Run(First, stop.Token, CancellationToken.None), Is.EqualTo(Closed(Day(2))));
    }
}
