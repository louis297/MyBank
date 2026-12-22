using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Payments;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R32, R48 and R49: the ticks of intake, in a small host of the test's, each on a fresh database.</summary>
public class IntakeWorkerTests
{
    /// <summary>What the worker says when a tick has ended. The line about a run that failed speaks of the next tick too.</summary>
    private const string NextTick = "for its next tick";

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
    public async Task With_no_backend_the_host_starts_runs_no_tick_and_says_so_once()
    {
        await using var database = await TestRun.FreshDatabase();
        await StartedFeed(database.Channels);

        await using var host = await WorkerHost.Start(database.Channels, backend: null);
        await Task.Delay(300);

        var warnings = host.Logs.Entries.Where(entry => entry.Level == LogLevel.Warning).ToList();
        Assert.That(warnings, Has.Count.EqualTo(1));
        Assert.That(warnings[0].Message, Does.Contain("no backend"));
        Assert.That(host.Logs.Entries.Where(entry => entry.Message.Contains(NextTick, StringComparison.Ordinal)), Is.Empty);
    }

    /// <summary>The work of Channels, composed into a small host of the test's, with its own clock and logs.</summary>
    private sealed class WorkerHost : IAsyncDisposable
    {
        private readonly IHost _host;

        private WorkerHost(IHost host, FakeTimeProvider time, ListLoggerProvider logs)
        {
            _host = host;
            Time = time;
            Logs = logs;
        }

        public FakeTimeProvider Time { get; }

        public ListLoggerProvider Logs { get; }

        public static async Task<WorkerHost> Start(string channels, IBackendActivity? backend, string? interval = null, string? runs = null)
        {
            var values = new Dictionary<string, string?> { ["ConnectionStrings:Channels"] = channels };
            if (interval is not null)
            {
                values[IntakeSettings.IntervalKey] = interval;
            }

            if (runs is not null)
            {
                values[IntakeSettings.MaxConcurrentRunsKey] = runs;
            }

            var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
            builder.Configuration.AddInMemoryCollection(values);
            var logs = new ListLoggerProvider();
            builder.Logging.SetMinimumLevel(LogLevel.Debug).AddProvider(logs);
            var time = new FakeTimeProvider(Now);
            builder.Services.AddSingleton<TimeProvider>(time);
            builder.Services.AddHealthChecks();
            builder.Services.AddChannelsStore(builder.Configuration);
            builder.Services.AddSingleton<IKnownBookings, NoBookings>();
            builder.Services.AddChannelsIntake(builder.Configuration, backend is null ? null : _ => backend);
            var host = builder.Build();
            await host.StartAsync();
            return new WorkerHost(host, time, logs);
        }

        /// <summary>Waits until the worker has said, this many times in all, that it waits for its next tick.</summary>
        public async Task WaitForTicks(int count)
        {
            await Until(() => Logs.Entries.Count(entry => entry.Message.Contains(NextTick, StringComparison.Ordinal)) >= count);
            await Task.Delay(100);
        }

        public async Task Until(Func<bool> condition)
        {
            for (var waited = 0; !condition(); waited++)
            {
                if (waited > 500)
                {
                    Assert.Fail("The condition did not come about in 10 seconds.");
                }

                await Task.Delay(20);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _host.StopAsync();
            _host.Dispose();
        }
    }
}
