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
