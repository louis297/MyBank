using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Intake;
using MyBank.Payments;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests.Support;

/// <summary>The work of Channels, composed into a small host of the test's, with its own clock and logs.</summary>
internal sealed class WorkerHost : IAsyncDisposable
{
    /// <summary>What the worker says when a tick has ended. The line about a run that failed speaks of the next tick too.</summary>
    public const string NextTick = "for its next tick";

    private static readonly Regex AskedFor = new("^Intake asked for ([0-9]+) runs, ");
    private static readonly Regex RunEnded = new("^The run of intake for the feed [0-9]+ has ended\\.$");

    private readonly IHost _host;

    private WorkerHost(IHost host, FakeTimeProvider time, ListLoggerProvider logs)
    {
        _host = host;
        Time = time;
        Logs = logs;
    }

    public FakeTimeProvider Time { get; }

    public ListLoggerProvider Logs { get; }

    public IServiceProvider Services => _host.Services;

    public static async Task<WorkerHost> Start(string channels, CannedBackend? backend, string? interval = null, string? runs = null)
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
        builder.Services.AddChannelsIntake(builder.Configuration, backend is null ? null : _ => new IntakeBackend(backend, backend));
        var host = builder.Build();
        await host.StartAsync();
        return new WorkerHost(host, time, logs);
    }

    /// <summary>Waits until so many ticks have ended, and every run that they asked for.</summary>
    public async Task WaitForTicks(int count)
    {
        await WaitForTicksAlone(count);
        await Until(() => Logs.Entries.Sum(entry => AskedFor.Match(entry.Message) is { Success: true } asked ? int.Parse(asked.Groups[1].Value, CultureInfo.InvariantCulture) : 0)
            == Logs.Entries.Count(entry => RunEnded.IsMatch(entry.Message)));
    }

    /// <summary>How many ticks have ended.</summary>
    public int Ticks => Logs.Entries.Count(entry => entry.Message.Contains(NextTick, StringComparison.Ordinal));

    /// <summary>Waits until so many ticks have ended, and for no run (CH11 R1). The worker then waits for the time to go on.</summary>
    public async Task WaitForTicksAlone(int count)
    {
        await Until(() => Ticks >= count);
        await Task.Delay(100);
    }

    /// <summary>Waits until so many runs of a feed have ended, and the worker may ask for its next (CH11 R2).</summary>
    public Task WaitForRuns(int feedId, int count) => Until(() => RunsEnded(feedId) >= count);

    /// <summary>How many runs of a feed have ended.</summary>
    public int RunsEnded(int feedId) => Logs.Entries.Count(entry => entry.Message == $"The run of intake for the feed {feedId} has ended.");

    /// <summary>What the worker said each time it passed the feed of an account over (CH11 R5).</summary>
    public IReadOnlyList<string> PassedOver(string account) =>
    [
        .. Logs.Entries
            .Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("passed over", StringComparison.Ordinal) && entry.Message.Contains(account, StringComparison.Ordinal))
            .Select(entry => entry.Message),
    ];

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

    /// <summary>The work of intake, as it goes on or as it ended.</summary>
    public Task Work => _host.Services.GetServices<IHostedService>().OfType<IntakeWorker>().Single().ExecuteTask!;

    /// <summary>Stops the host, and gives the work of intake as it ended.</summary>
    public async Task<Task> Stopped()
    {
        var work = Work;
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
