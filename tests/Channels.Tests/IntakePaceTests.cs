using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.ServedFeed;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH11 R1 to R6: a tick of intake waits for no run, so a feed has a pace of its own. Each test has a small host and a fresh
/// database. The feeds have a credit of 1.00, booked on 2026-12-05, and the backend's business date is 2026-12-06.
/// </summary>
public class IntakePaceTests
{
    private const string GoesOn = "goes on";
    private const string Waits = "waits for a slot";
    private const string FirstTick = "2026-12-22T09:30:00Z";

    // ---- R1, R2 and R5: a tick waits for no run, and passes a feed over whose run has not ended ----

    [Test]
    public async Task A_tick_ends_while_a_run_goes_on_and_the_other_feed_is_taken_in()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        slow.Canned.HoldBack();

        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00");
        await host.WaitForTicksAlone(1);
        await host.WaitForRuns(quick.FeedId, 1);

        Assert.That(await Entries(database.Channels, quick.FeedId), Has.Count.EqualTo(1));
        Assert.That(await Checks(database.Channels, quick.FeedId), Has.Count.EqualTo(1));
        Assert.That((slow.Canned.Calls, await Entries(database.Channels, slow.FeedId)), Is.EqualTo((1, Array.Empty<object>())));
    }

    [Test]
    public async Task A_feed_whose_run_goes_on_is_passed_over_with_a_warning_and_has_its_next_run_at_the_tick_after_it_ended()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        slow.Canned.HoldBack();
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00");
        await host.WaitForTicksAlone(1);
        await host.WaitForRuns(quick.FeedId, 1);

        for (var tick = 2; tick <= 4; tick++)
        {
            await Tick(host, tick);
            await host.WaitForRuns(quick.FeedId, tick);
        }

        Assert.That((quick.Canned.Calls, slow.Canned.Calls), Is.EqualTo((4, 1)));
        Assert.That(host.PassedOver(slow.Account), Has.Count.EqualTo(3).And.All.Contains(GoesOn).And.All.Contains(FirstTick));
        Assert.That(host.PassedOver(quick.Account), Is.Empty);

        slow.Canned.LetGo();
        await host.WaitForRuns(slow.FeedId, 1);
        Assert.That(await Entries(database.Channels, slow.FeedId), Has.Count.EqualTo(1));
        Assert.That(await Checks(database.Channels, slow.FeedId), Has.Count.EqualTo(1));

        await Tick(host, 5);
        await host.WaitForRuns(slow.FeedId, 2);
        Assert.That(slow.Canned.Calls, Is.EqualTo(2));
        Assert.That(host.Logs.Entries.Count(entry => entry.Level >= LogLevel.Warning), Is.EqualTo(3), "the fifth tick passed no feed over");
    }

    [Test]
    public async Task With_no_slow_feed_every_feed_has_its_run_at_each_tick()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var feeds = new[] { await Fed(database, backend), await Fed(database, backend), await Fed(database, backend) };
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00");
        await host.WaitForTicks(1);
        await Tick(host, 2);
        await host.WaitForTicks(2);
        await Tick(host, 3);
        await host.WaitForTicks(3);

        Assert.That(feeds.Select(feed => feed.Canned.Calls), Is.EqualTo(new[] { 3, 3, 3 }));
        Assert.That(host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Warning), Is.Empty);
    }

    // ---- R3: the slots ----

    [Test]
    public async Task A_run_that_finds_no_slot_free_waits_and_its_feed_is_asked_for_once_however_many_ticks_go_by()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        slow.Canned.HoldBack();
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00", runs: "1");
        await host.WaitForTicksAlone(1);
        await Tick(host, 2);
        await Tick(host, 3);

        Assert.That(quick.Canned.Calls, Is.Zero);
        Assert.That(host.PassedOver(quick.Account), Has.Count.EqualTo(2).And.All.Contains(Waits).And.All.Contains(FirstTick));
        Assert.That(host.PassedOver(slow.Account), Has.Count.EqualTo(2).And.All.Contains(GoesOn));

        slow.Canned.LetGo();
        await host.WaitForRuns(quick.FeedId, 1);
        await Task.Delay(300);
        Assert.That((quick.Canned.Calls, slow.Canned.Calls), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task Runs_that_wait_get_a_slot_in_the_order_in_which_they_were_asked_for()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (first, second, third) = (await Fed(database, backend), await Fed(database, backend), await Fed(database, backend));
        first.Canned.HoldBack();
        second.Canned.HoldBack();
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00", runs: "1");
        await host.WaitForTicksAlone(1);

        first.Canned.LetGo();
        await host.Until(() => second.Canned.Calls == 1);
        await Tick(host, 2);
        Assert.That(host.PassedOver(first.Account), Is.Empty);
        Assert.That(host.PassedOver(second.Account), Has.Count.EqualTo(1).And.All.Contains(GoesOn));
        Assert.That(host.PassedOver(third.Account), Has.Count.EqualTo(1).And.All.Contains(Waits));

        second.Canned.LetGo();
        await host.WaitForRuns(first.FeedId, 2);
        Assert.That(backend.Asked, Is.EqualTo(new[] { first.Account, second.Account, third.Account, first.Account }));
    }

    [Test]
    public async Task The_limit_of_runs_holds_across_ticks()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var feeds = new List<FedFeed>();
        for (var n = 0; n < 5; n++)
        {
            feeds.Add(await Fed(database, backend));
            feeds[n].Canned.HoldBack();
        }

        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00", runs: "2");
        await host.WaitForTicksAlone(1);
        await Tick(host, 2);
        await Tick(host, 3);

        Assert.That(backend.MostAtOnce, Is.EqualTo(2));
        Assert.That(backend.Asked, Is.EquivalentTo(new[] { feeds[0].Account, feeds[1].Account }));
    }

    // ---- R4: the business date of a run ----

    [Test]
    public async Task A_run_that_waited_has_the_business_date_of_the_tick_that_asked_for_it()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        slow.Canned.HoldBack();
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00", runs: "1");
        await host.WaitForTicksAlone(1);
        backend.BusinessDate = December(7);
        await Tick(host, 2);

        slow.Canned.LetGo();
        await host.WaitForRuns(quick.FeedId, 1);
        Assert.That(await CheckedAt(quick.FeedId), Is.EqualTo(new BusinessDate?[] { December(6) }));
        Assert.That(await Ended(quick.FeedId), Is.EqualTo(new[] { December(5) }));

        await Tick(host, 3);
        await host.WaitForRuns(quick.FeedId, 2);
        Assert.That(await CheckedAt(quick.FeedId), Is.EqualTo(new BusinessDate?[] { December(6), December(7) }));
        Assert.That(await Ended(quick.FeedId), Is.EqualTo(new[] { December(5), December(6) }));

        async Task<IEnumerable<BusinessDate?>> CheckedAt(int feedId) => (await Checks(database.Channels, feedId)).Select(check => check.BusinessDate);
        async Task<IEnumerable<BusinessDate>> Ended(int feedId) => (await StatementDays(database.Channels, feedId)).Select(day => day.StatementDate);
    }

    [Test]
    public async Task A_run_that_a_held_tick_asked_for_has_no_date_also_when_the_jump_has_ended_by_the_time_it_goes_on()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00", runs: "1");
        await host.WaitForTicks(1);
        backend.BusinessDate = BusinessDate.Of(2027, 1, 1);
        slow.Canned.HoldBack();
        await Tick(host, 2);
        Assert.That(
            await new BusinessDateConfirming(Contexts(database.Channels), host.Time, NullLogger<BusinessDateConfirming>.Instance).Confirm("2027-01-01", "local", CancellationToken.None),
            Is.EqualTo(new ConfirmBusinessDateOutcome.Confirmed()));

        slow.Canned.LetGo();
        await host.WaitForRuns(quick.FeedId, 2);

        Assert.That((await Checks(database.Channels, quick.FeedId)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { December(6), null }));
        Assert.That((await StatementDays(database.Channels, quick.FeedId)).Select(day => day.StatementDate), Is.EqualTo(new[] { December(5) }));
    }

    // ---- R2 and R6: a run that fails, a feed that is withdrawn, a host that stops, and two workers ----

    [Test]
    public async Task A_run_whose_backend_fails_ends_neither_the_tick_nor_another_run_and_its_feed_has_a_run_at_the_next_tick()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        slow.Canned.Throws = new InvalidOperationException("The made-up fault 7b20.");
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00");
        await host.WaitForTicks(1);

        Assert.That(await Entries(database.Channels, quick.FeedId), Has.Count.EqualTo(1));
        Assert.That(host.Logs.Entries.Count(entry => entry.Level == LogLevel.Error), Is.EqualTo(1));

        await Tick(host, 2);
        await host.WaitForTicks(2);
        Assert.That((slow.Canned.Calls, quick.Canned.Calls), Is.EqualTo((2, 2)));
        Assert.That(host.PassedOver(slow.Account), Is.Empty);
    }

    [Test]
    public async Task A_feed_that_is_withdrawn_while_its_run_waits_is_not_taken_in_and_has_no_run_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        slow.Canned.HoldBack();
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00", runs: "1");
        await host.WaitForTicksAlone(1);
        await Withdrawn(database.Channels, quick.Account);

        slow.Canned.LetGo();
        await host.WaitForRuns(quick.FeedId, 1);
        var asked = quick.Canned.Calls;
        await Tick(host, 2);
        await host.WaitForRuns(slow.FeedId, 2);

        Assert.That(await Entries(database.Channels, quick.FeedId), Is.Empty);
        Assert.That(await Checks(database.Channels, quick.FeedId), Is.Empty);
        Assert.That((quick.Canned.Calls, host.PassedOver(quick.Account).Count), Is.EqualTo((asked, 0)));
    }

    [Test]
    public async Task A_host_that_stops_starts_no_run_that_waits_and_has_stopped_when_the_run_that_goes_on_has_ended()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        slow.Canned.HoldBack();
        var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00", runs: "1");
        await host.WaitForTicksAlone(1);
        await host.Until(() => slow.Canned.Calls == 1);

        await host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20));

        Assert.That((slow.Canned.Calls, quick.Canned.Calls, host.Ticks), Is.EqualTo((1, 0, 1)));
        Assert.That(host.RunsEnded(slow.FeedId), Is.EqualTo(1), "the host has stopped when the run has ended");
        Assert.That(await Entries(database.Channels, slow.FeedId), Is.Empty);
        Assert.That(host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Warning), Is.Empty);
    }

    [Test]
    public async Task From_when_the_host_is_asked_to_stop_no_tick_begins_and_no_run_that_waits_is_started_also_while_other_work_still_stops()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = Backend();
        var (slow, quick) = (await Fed(database, backend), await Fed(database, backend));
        slow.Canned.HoldBack();
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00", runs: "1");
        await host.WaitForTicksAlone(1);

        // The host is asked, and has not come to stop intake: the work of bank-worker stops one after the other.
        host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
        slow.Canned.LetGo();
        await host.WaitForRuns(slow.FeedId, 1);
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await Task.Delay(300);

        Assert.That((quick.Canned.Calls, host.Ticks), Is.EqualTo((0, 1)));
    }

    [Test]
    public async Task Two_workers_append_every_entry_once_and_each_passes_a_feed_over_only_while_its_own_run_goes_on()
    {
        await using var database = await TestRun.FreshDatabase();
        var (held, free) = (Backend(), Backend());
        var feed = await Fed(database, held);
        free.Account(feed.Account).Credit("1", 1m);
        feed.Canned.HoldBack();
        await using var one = await WorkerHost.Start(database.Channels, held, interval: "00:01:00");
        await one.Until(() => feed.Canned.Calls == 1);
        await using var other = await WorkerHost.Start(database.Channels, free, interval: "00:01:00");
        await Task.WhenAll(one.WaitForTicksAlone(1), other.WaitForTicksAlone(1));

        for (var tick = 2; tick <= 20; tick++)
        {
            await other.WaitForRuns(feed.FeedId, tick - 1);
            if (tick == 11)
            {
                feed.Canned.Credit("2", 2m).LetGo();
                free.Account(feed.Account).Credit("2", 2m);
                await one.WaitForRuns(feed.FeedId, 1);
            }
            else if (tick > 11)
            {
                await one.WaitForRuns(feed.FeedId, tick - 10);
            }

            await Task.WhenAll(Tick(one, tick), Tick(other, tick));
        }

        Assert.That((await Entries(database.Channels, feed.FeedId)).Select(entry => entry.SourceId), Is.EqualTo(new[] { "1", "2" }));
        Assert.That((one.PassedOver(feed.Account).Count, other.PassedOver(feed.Account).Count), Is.EqualTo((9, 0)));
        await Invariants.Hold(database.Channels, feed.FeedId);
    }

    private static CannedBackend Backend() => new() { BusinessDate = December(6) };

    /// <summary>A live feed with a credit of 1.00 to take in.</summary>
    private static async Task<FedFeed> Fed(TestDatabase database, CannedBackend backend)
    {
        var (account, feedId) = await StartedFeed(database.Channels);
        return new FedFeed(account, feedId, backend.Account(account).Credit("1", 1m));
    }

    /// <summary>Lets the time go on by one interval, and waits until the tick with the number has ended, and for no run.</summary>
    private static async Task Tick(WorkerHost host, int number)
    {
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.WaitForTicksAlone(number);
    }

    private sealed record FedFeed(string Account, int FeedId, CannedAccount Canned);
}
