using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Tests.Support;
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
        Assert.That(RunLog.Entries.Select(entry => entry.Level), Has.None.GreaterThan(Microsoft.Extensions.Logging.LogLevel.Information));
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
        Assert.That(RunLog.Entries.Select(entry => entry.Level), Has.None.GreaterThan(Microsoft.Extensions.Logging.LogLevel.Information));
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
