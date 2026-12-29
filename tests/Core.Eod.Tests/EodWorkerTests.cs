using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Store;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Interest.Tests.Support;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using static MyBank.Core.Ledger.Tests.Support.Statements;

namespace MyBank.Core.Eod.Tests;

/// <summary>CL1 R20, R23 and R29: EOD in a small host of the test's, whose clock the test moves.</summary>
public sealed class EodWorkerTests : EodFixture
{
    private static readonly BusinessDate Second = First.AddDays(1);
    private static readonly DateTimeOffset DueAt = new(2027, 3, 1, 11, 0, 0, TimeSpan.Zero);

    private readonly ListLoggerProvider _logs = new();

    [Test]
    public async Task It_ticks_when_the_host_has_started_and_one_interval_after_each_tick()
    {
        await InFastForward();
        await Request(First);
        using var host = await Start();
        await UntilTicks(1);
        Assert.That((await Picture()).Current!.Date, Is.EqualTo(Second));

        await Request(Second);
        Clock.Advance(TimeSpan.FromSeconds(9));
        await Task.Delay(100);
        Assert.That(Ticks, Is.EqualTo(1));

        Clock.Advance(TimeSpan.FromSeconds(1));
        await UntilTicks(2);
        Assert.That((await Picture()).Current!.Date, Is.EqualTo(First.AddDays(2)));
        await host.StopAsync();

        Assert.That(
            _logs.Entries.Where(entry => entry.Message.StartsWith("The new core", StringComparison.Ordinal)).Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { (LogLevel.Information, "The new core's business date is 2027-03-01, open, with the calendar mode fastForward.") }));
        AssertNoConnectionStringIsLogged();
    }

    [Test]
    public async Task With_a_core_that_was_never_started_it_says_so_once()
    {
        await Empty();
        using var host = await Start();
        await UntilTicks(1);
        Clock.Advance(TimeSpan.FromSeconds(10));
        await UntilTicks(2);
        await host.StopAsync();

        Assert.That(_logs.Entries.Count(entry => entry.Message == "The new core has no business date."), Is.EqualTo(1));
        Assert.That(_logs.Entries.Select(entry => entry.Level), Has.None.GreaterThan(LogLevel.Information));
    }

    [Test]
    public async Task A_tick_that_fails_is_logged_and_the_next_goes_on()
    {
        await InFastForward();
        await Request(First);
        await Scalar(Database.Owner, "DENY SELECT ON core.BusinessDateChange TO core_module");
        using var host = await Start();
        await UntilTicks(1);
        Assert.That(_logs.Entries.Count(entry => entry.Level == LogLevel.Error), Is.EqualTo(1));

        await Scalar(Database.Owner, "REVOKE SELECT ON core.BusinessDateChange TO core_module");
        Clock.Advance(TimeSpan.FromSeconds(10));
        await UntilTicks(2);
        await host.StopAsync();

        Assert.That((await Picture()).Current!.Date, Is.EqualTo(Second));
        AssertNoConnectionStringIsLogged();
    }

    [Test]
    public async Task Asked_to_stop_it_ends_the_close_that_is_under_way_and_begins_no_other()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt.AddDays(3));
        IHost host;
        Task end;
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Shared"))
        {
            host = await Start();
            await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
            end = host.StopAsync();
        }

        await end.WaitAsync(TimeSpan.FromSeconds(30));
        host.Dispose();

        var current = (await Picture()).Current!;
        Assert.That((current.Date, current.State), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(_logs.Entries.Select(entry => entry.Level), Has.None.EqualTo(LogLevel.Error));
    }

    [Test]
    public async Task A_step_that_fails_once_the_host_was_asked_to_stop_is_logged_and_ends_the_work_as_a_stop_does()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt.AddDays(3));
        IHost host;
        Task end;
        await using (await HeldLock.Take(Database, BusinessDateLock.Name, "Shared"))
        {
            host = await Start();
            await Locks.UntilWaiting(Database, BusinessDateLock.Name, 1);
            end = host.StopAsync();
            await Scalar(Database.Owner, "DENY SELECT ON core.BusinessDateChange TO core_module");
        }

        var worker = host.Services.GetServices<IHostedService>().OfType<EodWorker>().Single();
        Assert.That(async () => await end.WaitAsync(TimeSpan.FromSeconds(30)), Throws.Nothing);
        await Scalar(Database.Owner, "REVOKE SELECT ON core.BusinessDateChange TO core_module");
        var work = worker.ExecuteTask!;
        host.Dispose();

        Assert.That(work.Status, Is.EqualTo(TaskStatus.RanToCompletion), work.Exception?.ToString());
        Assert.That(
            _logs.Entries.Where(entry => entry.Level >= LogLevel.Error).Select(entry => entry.Message),
            Is.EqualTo(new[] { "A tick of EOD failed. The next tick goes on from what the store holds." }));
        var current = (await Picture()).Current!;
        Assert.That((current.Date, current.State), Is.EqualTo((First, BusinessDateState.Open)));
        AssertNoConnectionStringIsLogged();
    }

    /// <summary>PE3 R24: a host that starts while a date is closing says where its run stands.</summary>
    [TestCase(false, "Its run stands at the step fail.")]
    [TestCase(true, "Every step of its run has ended.")]
    public async Task Started_while_a_date_is_closing_it_says_at_which_step_the_run_stands(bool everyStepHasEnded, string where)
    {
        await InFastForward();
        var (counting, failing) = (new CountingStep(), new FailingStep());
        await Run(First, counting, failing);
        if (everyStepHasEnded)
        {
            await RunRecord().End(First, failing.Name, StepCount.Of(0), CancellationToken.None);
        }

        using var host = await Start(counting, failing);
        await UntilTicks(1);
        await host.StopAsync();

        Assert.That(
            _logs.Entries.Where(entry => entry.Message.StartsWith("The new core", StringComparison.Ordinal)).Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { (LogLevel.Information, $"The new core's business date is 2027-03-01, closing, with the calendar mode fastForward. {where}") }));
    }

    [Test]
    public async Task Started_with_a_list_that_lacks_a_step_that_began_it_says_that_the_run_stands_there()
    {
        await InFastForward();
        var counting = new CountingStep();
        await Run(First, counting, new FailingStep());

        using var host = await Start(counting);
        await UntilTicks(1);
        await host.StopAsync();

        Assert.That(
            _logs.Entries.Where(entry => entry.Message.StartsWith("The new core", StringComparison.Ordinal)).Select(entry => entry.Message),
            Is.EqualTo(new[] { "The new core's business date is 2027-03-01, closing, with the calendar mode fastForward. Its run stands at the step fail." }));
        await IsClosing(First);
    }

    /// <summary>A bank-worker with another list, which had begun the date, closes it while this one starts.</summary>
    [Test]
    public async Task Started_while_another_run_closes_the_date_it_says_where_the_core_stands_after_that()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt);
        var (counting, failing) = (new CountingStep(), new FailingStep());
        Assert.That(await Run(First, counting, failing), Is.EqualTo(Stopped("fail", StoppedReason.Failed)));
        failing.Passes = true;

        // The worker reads the clock for the first time when it has read that the date is closing, and before it reads the run.
        var overtaken = new OvertakenClock(Clock, times: 1, async () => Assert.That(await Run(First, counting, failing), Is.EqualTo(Closed(Second))));
        using var host = await Start(overtaken, counting, new CountingStep("another"));
        await UntilTicks(1);
        await host.StopAsync();

        Assert.That(_logs.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message), Is.Empty);
        Assert.That(
            _logs.Entries.Where(entry => entry.Message.StartsWith("The new core", StringComparison.Ordinal)).Select(entry => (entry.Level, entry.Message)),
            Is.EqualTo(new[] { (LogLevel.Information, "The new core's business date is 2027-03-02, open, with the calendar mode realCalendar.") }));
    }

    [Test]
    public async Task Asked_to_stop_in_a_step_the_host_stops_and_the_next_one_goes_on()
    {
        await InFastForward("NZD");
        await Request(First);
        var posting = await Posting();
        posting.Waits = new WaitingPage(2);
        using (var host = await Start(posting))
        {
            await posting.Waits.Came;
            var end = await AskedToStop(host);
            posting.Waits.GoOn();
            await end.WaitAsync(TimeSpan.FromSeconds(30));
        }

        await IsClosing(First);
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, First, null }));
        Assert.That(await RecordedOf(First), Is.EqualTo(new[] { ("post", (long?)null) }));
        Assert.That(_logs.Entries.Select(entry => entry.Level), Has.None.EqualTo(LogLevel.Error));

        var ticks = Ticks;
        using var next = await Start(posting);
        await UntilTicks(ticks + 1);
        await next.StopAsync();
        Assert.That(await Stands(), Is.EqualTo((Second, BusinessDateState.Open)));
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, First, First }));
        Assert.That(await LinesAgainst(posting.Debited), Is.EqualTo(3));
    }

    [Test]
    public async Task A_page_that_has_not_ended_20_seconds_after_the_stop_is_cut_off()
    {
        await InFastForward("NZD");
        await Request(First);
        var posting = await Posting();
        posting.Waits = new WaitingPage(2);
        using var host = await Start(posting);
        await posting.Waits.Came;
        var end = await AskedToStop(host);

        Clock.Advance(TimeSpan.FromSeconds(19));
        await Task.Delay(100);
        Assert.That(end.IsCompleted, Is.False);

        Clock.Advance(TimeSpan.FromSeconds(1));
        await end.WaitAsync(TimeSpan.FromSeconds(30));
        await IsClosing(First);
        Assert.That(await PostedFor(First), Is.EqualTo(new BusinessDate?[] { First, null, null }));
        Assert.That(_logs.Entries.Select(entry => entry.Level), Has.None.EqualTo(LogLevel.Error));
    }

    [Test]
    public async Task A_step_that_throws_once_the_host_was_asked_to_stop_is_logged_and_the_host_stops()
    {
        await InFastForward();
        await Request(First);
        var (came, goOn) = (new TaskCompletionSource(), new TaskCompletionSource());
        var counting = new CountingStep
        {
            Meanwhile = async () =>
            {
                came.SetResult();
                await goOn.Task;
                throw new InvalidOperationException("It fails after the stop.");
            },
        };
        using var host = await Start(counting);
        await came.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var end = await AskedToStop(host);
        goOn.SetResult();
        await end.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.That(_logs.Entries.Where(entry => entry.Level == LogLevel.Error).Select(entry => entry.Message), Is.EqualTo(new[]
        {
            "The step count of the business date 2027-03-01 failed. The date stays closing, and the next tick takes the step up again.",
        }));
        await IsClosing(First);
    }

    /// <summary>Asks the host to stop, and gives its end once its work has been told.</summary>
    private static async Task<Task> AskedToStop(IHost host)
    {
        var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(told.SetResult);
        var end = host.StopAsync();
        await told.Task.WaitAsync(TimeSpan.FromSeconds(30));
        return end;
    }

    private int Ticks => _logs.Entries.Count(entry => entry.Message.Contains("for its next tick", StringComparison.Ordinal));

    private Task<IHost> Start(params IEodStep[] steps) => Start(Clock, steps);

    private async Task<IHost> Start(TimeProvider clock, params IEodStep[] steps)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Logging.SetMinimumLevel(LogLevel.Debug).AddFilter("Microsoft", LogLevel.None).AddProvider(_logs);
        builder.Services
            .AddSingleton(clock)
            .AddSingleton(Calendar)
            .AddSingleton(_ => LedgerStore.Contexts(Database.Core))
            .AddSingleton(_ => Transactions(TimeSpan.FromSeconds(30)))
            .AddSingleton<BusinessDateReading>()
            .AddSingleton(_ => EodStore.Contexts(Database.Core))
            .AddSingleton(new EodSteps(steps))
            .AddSingleton<RunRecord>()
            .AddSingleton<RunReading>()
            .AddSingleton<EodRunning>()
            .AddSingleton<CloseRequestsForEod>()
            .AddSingleton<BusinessDateClosing>()
            .AddSingleton(EodSettings.Default)
            .AddSingleton<EodTick>()
            .AddHostedService<EodWorker>();
        var host = builder.Build();
        await host.StartAsync();
        return host;
    }

    /// <summary>Waits until so many ticks have ended, and the worker waits for the next.</summary>
    private async Task UntilTicks(int count)
    {
        for (var waited = 0; Ticks < count && waited < 1500; waited++)
        {
            await Task.Delay(20);
        }

        Assert.That(Ticks, Is.EqualTo(count));

        // The line is written just before the wait begins.
        await Task.Delay(100);
    }

    private void AssertNoConnectionStringIsLogged() =>
        Assert.That(_logs.Entries.Select(entry => entry.Message), Has.None.Contains("Password").And.None.Contains("Server="));
}
