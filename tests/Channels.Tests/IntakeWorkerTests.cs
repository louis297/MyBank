using System.Diagnostics.Metrics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R32, R48 and R49: the ticks of intake, in a small host of the test's, each on a fresh database.</summary>
public class IntakeWorkerTests
{
    [Test]
    public async Task The_first_tick_comes_when_the_host_has_started_and_the_next_one_interval_after()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend();
        var accounts = new List<CannedAccount>();
        for (var n = 0; n < 3; n++)
        {
            var (account, _) = await StartedFeed(database.Channels);
            accounts.Add(backend.Account(account).Credit("1", 1m));
        }

        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:00:05");

        await host.Until(() => accounts.All(account => account.Calls == 1));
        await host.WaitForTicks(1);
        host.Time.Advance(TimeSpan.FromSeconds(4));
        await Task.Delay(300);
        Assert.That(accounts.Select(account => account.Calls), Has.All.EqualTo(1));

        host.Time.Advance(TimeSpan.FromSeconds(1));
        await host.Until(() => accounts.All(account => account.Calls == 2));
    }

    [Test]
    public async Task A_feed_started_between_two_ticks_has_its_first_run_at_the_next_tick_and_a_stopped_feed_has_a_run_at_every_tick()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend();
        var (stoppedAccount, stoppedFeed) = await StartedFeed(database.Channels);
        var stopped = backend.Account(stoppedAccount).Credit("1", 1m);
        stopped.Balance = MyBank.Primitives.Money.Of(9m, stopped.Currency);
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:00:05");
        await host.Until(() => stopped.Calls == 1);
        await host.WaitForTicks(1);
        Assert.That((await FeedById(database.Channels, stoppedFeed)).StopReason, Is.EqualTo("balanceDiffers"));

        var (account, _) = await StartedFeed(database.Channels);
        var started = backend.Account(account).Credit("1", 1m);
        host.Time.Advance(TimeSpan.FromSeconds(5));

        await host.Until(() => started.Calls == 1 && stopped.Calls == 2);
    }

    [Test]
    public async Task A_withdrawn_feed_has_no_run_and_its_gauges_no_value_and_the_feed_that_replaces_it_has_both()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend();
        var (account, _) = await StartedFeed(database.Channels, "USD");
        var canned = backend.Account(account).Credit("1", 1m);
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:00:05");
        await host.WaitForTicks(1);
        using var meters = new FeedMeters(host.Services.GetRequiredService<IMeterFactory>());
        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.WaitForTicks(2);
        Assert.That(canned.Calls, Is.EqualTo(2));
        Assert.That(meters.Gauge(FeedAlerts.StoppedGauge), Is.EqualTo(new[] { (account, 1L) }));

        await Withdrawn(database.Channels, account);
        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.WaitForTicks(3);
        Assert.That(canned.Calls, Is.EqualTo(2));
        Assert.That(meters.Gauge(FeedAlerts.StoppedGauge), Is.Empty);
        Assert.That(meters.Gauge(FeedAlerts.LastAgreedCheckAgeGauge), Is.Empty);

        await StartedAgain(database.Channels, account);
        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.WaitForTicks(4);
        Assert.That(canned.Calls, Is.EqualTo(3));
        Assert.That(meters.Gauge(FeedAlerts.StoppedGauge), Is.EqualTo(new[] { (account, 0L) }));
        Assert.That(meters.Gauge(FeedAlerts.LastAgreedCheckAgeGauge), Is.EqualTo(new[] { (account, 0L) }));
    }

    [Test]
    public async Task At_most_so_many_runs_go_on_at_once()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend();
        var waiting = 0;
        var gates = new List<TaskCompletionSource>();
        for (var n = 0; n < 5; n++)
        {
            var (account, _) = await StartedFeed(database.Channels);
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            gates.Add(gate);
            backend.Account(account).Credit("1", 1m).Before = async token =>
            {
                Interlocked.Increment(ref waiting);
                await gate.Task.WaitAsync(TimeSpan.FromSeconds(20), token);
                Interlocked.Decrement(ref waiting);
            };
        }

        await using var host = await WorkerHost.Start(database.Channels, backend, runs: "2");

        await host.Until(() => Volatile.Read(ref waiting) == 2);
        await Task.Delay(300);
        Assert.That(Volatile.Read(ref waiting), Is.EqualTo(2));
        var entered = backend.Calls();
        Assert.That(entered, Is.EqualTo(2));

        foreach (var gate in gates)
        {
            if (gate.TrySetResult())
            {
                break;
            }
        }

        await host.Until(() => backend.Calls() == 3);
        foreach (var gate in gates)
        {
            gate.TrySetResult();
        }
    }

    [Test]
    public async Task A_run_that_throws_ends_neither_the_tick_nor_the_host()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend();
        await using (var connection = new SqlConnection(database.Channels))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand(
                "INSERT INTO channels.Feed (AccountNumber, Currency, StartedAt, StartedBy, LastSequenceNumber, LastStatementBalance, ServingLimit) " +
                "VALUES (N'9900010000045000', 'NZD', '2026-12-22T00:00:00+00:00', N'test', 0, 0, 0)",
                connection);
            await command.ExecuteNonQueryAsync();
        }

        var (account, _) = await StartedFeed(database.Channels);
        var sound = backend.Account(account).Credit("1", 1m);
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:00:05");

        await host.Until(() => sound.Calls == 1);
        await host.WaitForTicks(1);
        Assert.That(host.Logs.Entries.Where(entry => entry.Level == LogLevel.Error), Is.Not.Empty);

        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.Until(() => sound.Calls == 2);
    }

    [Test]
    public async Task A_host_asked_to_stop_while_a_run_waits_inside_the_backend_stops_and_the_page_is_not_taken_in()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend();
        var (account, feedId) = await StartedFeed(database.Channels);
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Before = token => Task.Delay(Timeout.Infinite, token);
        var host = await WorkerHost.Start(database.Channels, backend);
        await host.Until(() => canned.Calls == 1);

        await host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20));

        Assert.That(await Entries(database.Channels, feedId), Is.Empty);
        Assert.That((await FeedById(database.Channels, feedId)).IntakePosition, Is.Null);
    }

    [Test]
    public async Task A_backend_that_fails_as_the_host_stops_is_logged_and_intake_ends_as_a_stop_ends_it()
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend { BusinessDateBefore = CannedBackend.FailsWhenCutOff };
        var host = await WorkerHost.Start(database.Channels, backend);
        await host.Until(() => backend.BusinessDateCalls == 1);

        var work = await host.Stopped();

        Assert.That(work.Status, Is.EqualTo(TaskStatus.RanToCompletion), work.Exception?.ToString());
        Assert.That(
            host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error).Select(entry => entry.Message),
            Is.EqualTo(new[] { "The backend failed while intake asked for its business date. No date ends in this tick." }));
    }

    [TestCase("channels.Feed", "Intake could not read the feeds of the store. The next tick tries again.")]
    [TestCase("channels.AcceptedBusinessDate", "Intake could not decide about the business date 2026-12-05. No date ends in this tick.")]
    public async Task A_read_of_the_store_that_the_stop_cuts_off_is_logged_and_intake_ends_as_a_stop_ends_it(string table, string said)
    {
        await using var database = await TestRun.FreshDatabase();
        var backend = new CannedBackend { BusinessDate = CannedAccount.DefaultDate };
        WorkerHost host;
        Task work;

        // The tick waits where it reads the table, and the stop cuts that read off.
        await using (var held = await HeldTable.Take(database, table))
        {
            host = await WorkerHost.Start(database.Channels, backend);
            await held.UntilOneWaits(host.Work);
            work = await host.Stopped();
        }

        Assert.That(work.Status, Is.EqualTo(TaskStatus.RanToCompletion), work.Exception?.ToString());
        Assert.That(host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Error).Select(entry => entry.Message), Is.EqualTo(new[] { said }));
    }

    [Test]
    public async Task With_no_backend_the_host_starts_runs_no_tick_and_says_so_once()
    {
        await using var database = await TestRun.FreshDatabase();
        await StartedFeed(database.Channels);

        await using var host = await WorkerHost.Start(database.Channels, backend: null);
        await Task.Delay(300);

        var warnings = host.Logs.Entries.Where(entry => entry.Level == LogLevel.Warning).ToList();
        Assert.That(warnings, Has.Count.EqualTo(1));
        Assert.That(warnings[0].Message, Does.Contain("no backend"));
        Assert.That(host.Logs.Entries.Where(entry => entry.Message.Contains(WorkerHost.NextTick, StringComparison.Ordinal)), Is.Empty);
    }
}
