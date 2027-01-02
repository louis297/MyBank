using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Backend;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Channels.Tests;

/// <summary>CH9 R27 to R29, and CH7 R25 to R27: the backend watch and the check channels:backend, in a small host of the test's.</summary>
public sealed class BackendWatchTests
{
    private static readonly BusinessDate December5 = BusinessDate.Of(2026, 12, 5);
    private static readonly BusinessDate December6 = BusinessDate.Of(2026, 12, 6);
    private static readonly BusinessDate December7 = BusinessDate.Of(2026, 12, 7);

    private const string Reachable = "mybank.channels.backend.reachable";
    private const string LastAnswerAge = "mybank.channels.backend.last_answer.age";
    private static readonly DateTimeOffset Start = StoreFixture.Now;

    [Test]
    public async Task The_first_question_is_asked_when_the_host_has_started_and_the_check_is_degraded_until_it_has_ended()
    {
        var gate = new TaskCompletionSource();
        var backend = new CannedBackend { BusinessDate = December6, BusinessDateBefore = token => gate.Task.WaitAsync(token) };
        await using var host = await WatchHost.Start(backend);
        await host.Until(() => backend.BusinessDateCalls == 1);
        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Degraded, (string?)null)));

        gate.SetResult();
        await host.WaitForQuestions(1);

        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Healthy, "2026-12-06")));
        Assert.That(host.Gauge(), Is.EqualTo(new[] { 20261206 }));
        Assert.That(host.Logged, Is.EqualTo(new[] { LogLevel.Information }));
        Assert.That(host.Messages[0], Does.Contain("2026-12-06"));
    }

    [Test]
    public async Task The_next_question_comes_one_interval_after_the_answer_and_one_that_changes_nothing_logs_nothing()
    {
        var backend = new CannedBackend { BusinessDate = December6 };
        await using var host = await WatchHost.Start(backend, "00:00:05");
        await host.WaitForQuestions(1);

        host.Time.Advance(TimeSpan.FromSeconds(4));
        await Task.Delay(300);
        Assert.That(backend.BusinessDateCalls, Is.EqualTo(1));
        host.Time.Advance(TimeSpan.FromSeconds(1));
        await host.WaitForQuestions(2);

        Assert.That(backend.BusinessDateCalls, Is.EqualTo(2));
        Assert.That(host.Logged, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Without_a_setting_the_interval_is_a_minute()
    {
        var backend = new CannedBackend { BusinessDate = December6 };
        await using var host = await WatchHost.Start(backend);
        await host.WaitForQuestions(1);

        host.Time.Advance(TimeSpan.FromSeconds(59));
        await Task.Delay(300);
        Assert.That(backend.BusinessDateCalls, Is.EqualTo(1));
        host.Time.Advance(TimeSpan.FromSeconds(1));

        await host.WaitForQuestions(2);
    }

    [Test]
    public async Task A_date_that_moves_is_reported_with_both_dates_and_one_that_moves_back_as_a_warning()
    {
        var backend = new CannedBackend { BusinessDate = December6 };
        await using var host = await WatchHost.Start(backend);
        await host.WaitForQuestions(1);

        backend.BusinessDate = December7;
        await host.Next(2);
        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Healthy, "2026-12-07")));
        Assert.That(host.Gauge(), Is.EqualTo(new[] { 20261207 }));
        Assert.That(host.Logged, Is.EqualTo(new[] { LogLevel.Information, LogLevel.Information }));
        Assert.That(host.Messages[1], Does.Contain("2026-12-06").And.Contain("2026-12-07"));

        backend.BusinessDate = December5;
        await host.Next(3);
        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Healthy, "2026-12-05")));
        Assert.That(host.Logged.Skip(2), Is.EqualTo(new[] { LogLevel.Warning }));
        Assert.That(host.Messages[2], Does.Contain("2026-12-07").And.Contain("2026-12-05"));
    }

    [Test]
    public async Task Unreachable_the_check_is_degraded_with_the_last_date_and_the_log_says_so_once_and_once_when_it_is_back()
    {
        var backend = new CannedBackend { BusinessDate = December6 };
        await using var host = await WatchHost.Start(backend);
        await host.WaitForQuestions(1);

        backend.BusinessDateUnreachable = "the line is cut";
        for (var question = 2; question <= 5; question++)
        {
            await host.Next(question);
        }

        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Degraded, "2026-12-06")));
        Assert.That(host.Gauge(), Is.EqualTo(new[] { 20261206 }));
        Assert.That(host.Logged.Skip(1), Is.EqualTo(new[] { LogLevel.Warning }));
        Assert.That(host.Messages[1], Does.Contain("the line is cut"));

        backend.BusinessDateUnreachable = null;
        await host.Next(6);
        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Healthy, "2026-12-06")));
        Assert.That(host.Logged.Skip(2), Is.EqualTo(new[] { LogLevel.Information }));
    }

    [Test]
    public async Task Unreachable_from_the_start_there_is_no_date_and_one_warning()
    {
        var backend = new CannedBackend { BusinessDateUnreachable = "the line is cut" };
        await using var host = await WatchHost.Start(backend);
        await host.WaitForQuestions(1);
        await host.Next(2);

        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Degraded, (string?)null)));
        Assert.That(host.Gauge(), Is.Empty);
        Assert.That(host.Logged, Is.EqualTo(new[] { LogLevel.Warning }));
    }

    [Test]
    public async Task An_exception_of_the_backend_is_an_error_in_the_log_and_the_next_question_is_asked()
    {
        var backend = new CannedBackend { BusinessDate = December6, BusinessDateBefore = _ => throw new InvalidOperationException("broken adapter") };
        await using var host = await WatchHost.Start(backend);
        await host.WaitForQuestions(1);
        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Degraded, (string?)null)));
        Assert.That(host.Logged, Is.EqualTo(new[] { LogLevel.Error }));

        backend.BusinessDateBefore = null;
        await host.Next(2);

        Assert.That(await host.Check(), Is.EqualTo((HealthStatus.Healthy, "2026-12-06")));
    }

    [Test]
    public async Task Answered_the_check_and_the_gauges_say_when_and_how_long_ago()
    {
        var backend = new CannedBackend { BusinessDate = December6 };
        await using var host = await WatchHost.Start(backend, now: Start.AddMilliseconds(999));
        await host.WaitForQuestions(1);

        // The part of a second is cut off, and never rounded up (R26).
        Assert.That(await host.Fields(), Is.EqualTo("backend=canned businessDate=2026-12-06 answeredDateTime=2026-12-22T09:30:00Z"));
        Assert.That(host.Gauge(Reachable), Is.EqualTo(new[] { 1 }));

        host.Time.Advance(TimeSpan.FromSeconds(30));
        Assert.That(host.Gauge(LastAnswerAge), Is.EqualTo(new[] { 30 }));
    }

    [Test]
    public async Task Unreachable_the_check_says_since_when_until_the_backend_answers_and_the_log_names_that_time()
    {
        var backend = new CannedBackend { BusinessDate = December6 };
        await using var host = await WatchHost.Start(backend);
        await host.WaitForQuestions(1);

        backend.BusinessDateUnreachable = "the line is cut";
        await host.Next(2);
        const string away = "backend=canned businessDate=2026-12-06 answeredDateTime=2026-12-22T09:30:00Z unreachableSinceDateTime=2026-12-22T09:31:00Z";
        Assert.That(await host.Fields(), Is.EqualTo(away));
        Assert.That(host.Gauge(Reachable), Is.EqualTo(new[] { 0 }));
        Assert.That(host.Gauge(LastAnswerAge), Is.EqualTo(new[] { 60 }));

        await host.Next(3);
        await host.Next(4);
        Assert.That(await host.Fields(), Is.EqualTo(away));
        Assert.That(host.Gauge(LastAnswerAge), Is.EqualTo(new[] { 180 }));

        backend.BusinessDateUnreachable = null;
        await host.Next(5);
        Assert.That(await host.Fields(), Is.EqualTo("backend=canned businessDate=2026-12-06 answeredDateTime=2026-12-22T09:34:00Z"));
        Assert.That(host.Gauge(Reachable), Is.EqualTo(new[] { 1 }));
        Assert.That(host.Messages[^1], Does.Contain("2026-12-22T09:31:00Z"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Not_answered_from_the_start_the_check_says_since_the_first_question_ended(bool throws)
    {
        var backend = throws
            ? new CannedBackend { BusinessDate = December6, BusinessDateBefore = _ => throw new InvalidOperationException("broken adapter") }
            : new CannedBackend { BusinessDateUnreachable = "the line is cut" };
        await using var host = await WatchHost.Start(backend);
        await host.WaitForQuestions(1);
        await host.Next(2);

        Assert.That(await host.Fields(), Is.EqualTo("backend=canned unreachableSinceDateTime=2026-12-22T09:30:00Z"));
        Assert.That(host.Gauge(Reachable), Is.EqualTo(new[] { 0 }));
        Assert.That(host.Gauge(LastAnswerAge), Is.Empty);
    }

    [Test]
    public async Task Until_the_first_question_has_ended_the_check_has_the_backend_alone_and_the_gauges_no_value()
    {
        var gate = new TaskCompletionSource();
        var backend = new CannedBackend { BusinessDate = December6, BusinessDateBefore = token => gate.Task.WaitAsync(token) };
        await using var host = await WatchHost.Start(backend);
        await host.Until(() => backend.BusinessDateCalls == 1);

        Assert.That(await host.Fields(), Is.EqualTo("backend=canned"));
        Assert.That(host.Gauge(Reachable), Is.Empty);
        Assert.That(host.Gauge(LastAnswerAge), Is.Empty);
        gate.SetResult();
    }

    [Test]
    public async Task With_no_backend_nothing_is_asked_and_there_is_no_check()
    {
        await using var host = await WatchHost.Start(backend: null);

        Assert.That((await host.Health()).Entries, Is.Empty);
        Assert.That(host.Gauge(Reachable), Is.Empty);
        Assert.That(host.Gauge(LastAnswerAge), Is.Empty);
        Assert.That(host.Logged, Is.Empty);
    }

    [Test]
    public async Task A_host_asked_to_stop_while_a_question_waits_inside_the_backend_stops()
    {
        var backend = new CannedBackend { BusinessDate = December6, BusinessDateBefore = token => Task.Delay(Timeout.Infinite, token) };
        var host = await WatchHost.Start(backend);
        await host.Until(() => backend.BusinessDateCalls == 1);

        await host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20));

        Assert.That(host.Logged, Is.Empty);
    }

    [Test]
    public async Task A_backend_that_fails_as_the_host_stops_is_an_error_in_the_log_and_the_watch_ends_as_a_stop_ends_it()
    {
        var backend = new CannedBackend { BusinessDate = December6, BusinessDateBefore = CannedBackend.FailsWhenCutOff };
        var host = await WatchHost.Start(backend);
        await host.Until(() => backend.BusinessDateCalls == 1);

        var work = await host.Stopped();

        Assert.That(work.Status, Is.EqualTo(TaskStatus.RanToCompletion), work.Exception?.ToString());
        Assert.That(host.Logged, Is.EqualTo(new[] { LogLevel.Error }));
        Assert.That(host.Messages[0], Is.EqualTo("The backend failed while asked for its business date."));
    }

    [TestCase(null, "00:01:00")]
    [TestCase("00:00:01", "00:00:01")]
    [TestCase("01:00:00", "01:00:00")]
    public void An_interval_in_its_form_is_no_problem(string? text, string interval)
    {
        Assert.That(BackendWatchSettings.Check(Configuration(text)), Is.Empty);
        Assert.That(BackendWatchSettings.From(Configuration(text)).Interval, Is.EqualTo(TimeSpan.Parse(interval, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [TestCase("00:00:00")]
    [TestCase("01:00:01")]
    [TestCase("soon")]
    [TestCase("")]
    public void An_interval_outside_its_form_is_a_problem_that_names_the_variable(string text)
    {
        var problems = BackendWatchSettings.Check(Configuration(text));

        Assert.That(problems, Has.Count.EqualTo(1));
        Assert.That(problems[0], Does.StartWith("Channels__BackendWatch__Interval:"));
    }

    private static IConfiguration Configuration(string? interval) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [BackendWatchSettings.IntervalKey] = interval }.Where(pair => pair.Value is not null)).Build();

    /// <summary>The backend watch, composed into a small host of the test's, with its own clock, logs and meters.</summary>
    private sealed class WatchHost : IAsyncDisposable
    {
        private const string NextQuestion = "next question";

        private readonly IHost _host;
        private readonly ListLoggerProvider _logs;

        private WatchHost(IHost host, FakeTimeProvider time, ListLoggerProvider logs)
        {
            _host = host;
            Time = time;
            _logs = logs;
        }

        public FakeTimeProvider Time { get; }

        /// <summary>The levels of what the watch logged, but for its waits.</summary>
        public IReadOnlyList<LogLevel> Logged => [.. Entries.Select(entry => entry.Level)];

        public IReadOnlyList<string> Messages => [.. Entries.Select(entry => entry.Message)];

        private IEnumerable<ListLoggerProvider.Entry> Entries =>
            _logs.Entries.Where(entry => entry.Category == typeof(BackendWatch).FullName && entry.Level > LogLevel.Debug);

        public static async Task<WatchHost> Start(CannedBackend? backend, string? interval = null, DateTimeOffset? now = null)
        {
            var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
            builder.Configuration.AddConfiguration(Configuration(interval));
            var logs = new ListLoggerProvider();
            builder.Logging.SetMinimumLevel(LogLevel.Debug).AddProvider(logs);
            var time = new FakeTimeProvider(now ?? BackendWatchTests.Start);
            builder.Services.AddSingleton<TimeProvider>(time);
            builder.Services.AddHealthChecks();
            if (backend is not null)
            {
                builder.Services.AddChannelsHostBackend(backend.Name);
            }

            builder.Services.AddChannelsBackendWatch(builder.Configuration, backend is null ? null : _ => backend);
            var host = builder.Build();
            await host.StartAsync();
            return new WatchHost(host, time, logs);
        }

        public Task<HealthReport> Health() => _host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        /// <summary>The check channels:backend: its status, and its own field.</summary>
        public async Task<(HealthStatus Status, string? BusinessDate)> Check()
        {
            var entries = (await Health()).Entries;
            Assert.That(entries.Keys, Is.EqualTo(new[] { "channels:backend" }));
            var check = entries["channels:backend"];
            return (check.Status, check.Data.GetValueOrDefault("businessDate") as string);
        }

        /// <summary>The fields of the check channels:backend, in their order.</summary>
        public async Task<string> Fields() =>
            string.Join(' ', (await Health()).Entries["channels:backend"].Data.Select(field => $"{field.Key}={field.Value}"));

        /// <summary>What a gauge gives when it is read: that of the business date, unless another is named.</summary>
        public IReadOnlyList<int> Gauge(string name = "mybank.channels.backend.business_date")
        {
            var values = new List<int>();
            var factory = _host.Services.GetRequiredService<IMeterFactory>();
            using var listener = new MeterListener
            {
                InstrumentPublished = (instrument, reading) =>
                {
                    if (instrument.Meter.Name == FeedAlerts.MeterName && instrument.Name == name && ReferenceEquals(instrument.Meter.Scope, factory))
                    {
                        reading.EnableMeasurementEvents(instrument);
                    }
                },
            };
            listener.SetMeasurementEventCallback<int>((_, value, _, _) => values.Add(value));
            listener.Start();
            listener.RecordObservableInstruments();
            return values;
        }

        /// <summary>Moves the time on by the interval of a minute, and waits until so many questions in all have ended.</summary>
        public async Task Next(int questions)
        {
            Time.Advance(TimeSpan.FromMinutes(1));
            await WaitForQuestions(questions);
        }

        /// <summary>Waits until the watch has said, this many times in all, that it waits for its next question.</summary>
        public async Task WaitForQuestions(int count)
        {
            await Until(() => _logs.Entries.Count(entry => entry.Message.Contains(NextQuestion, StringComparison.Ordinal)) >= count);
            await Task.Delay(100);
        }

        public async Task Until(Func<bool> condition)
        {
            for (var waited = 0; !condition(); waited++)
            {
                if (waited > 250)
                {
                    Assert.Fail("The condition did not come about in 5 seconds.");
                }

                await Task.Delay(20);
            }
        }

        /// <summary>Stops the host, and gives the work of the watch as it ended.</summary>
        public async Task<Task> Stopped()
        {
            var work = _host.Services.GetRequiredService<BackendWatch>().ExecuteTask!;
            Assert.That(async () => await _host.StopAsync().WaitAsync(TimeSpan.FromSeconds(20)), Throws.Nothing);
            _host.Dispose();
            return work;
        }

        public async ValueTask DisposeAsync()
        {
            await _host.StopAsync();
            _host.Dispose();
        }
    }
}
