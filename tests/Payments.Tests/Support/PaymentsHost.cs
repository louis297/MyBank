using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Channels.Tests.Support;
using MyBank.Payments.Clearing;
using MyBank.Payments.Completion;

namespace MyBank.Payments.Tests.Support;

/// <summary>Completion or clearing, composed as bank-worker composes it, into a small host of the test's.</summary>
public sealed class PaymentsHost : IAsyncDisposable
{
    /// <summary>What the worker says when a tick has ended.</summary>
    private const string TickEnded = "for its next tick";

    private readonly IHost _host;

    private PaymentsHost(IHost host, ListLoggerProvider logs)
    {
        _host = host;
        Logs = logs;
    }

    public ListLoggerProvider Logs { get; }

    /// <summary>How many ticks have ended.</summary>
    public int Ticks => Logs.Entries.Count(entry => entry.Message.Contains(TickEnded, StringComparison.Ordinal));

    public IServiceProvider Services => _host.Services;

    /// <summary>The work of a worker of the host, as it goes on or as it ended.</summary>
    public Task WorkOf<TWorker>()
        where TWorker : BackgroundService =>
        _host.Services.GetServices<IHostedService>().OfType<TWorker>().Single().ExecuteTask!;

    public static Task<PaymentsHost> StartCompletion(string payments, IBackendBooking? backend, TimeProvider time, string? interval = null, IBookingGate? gate = null) =>
        Start(payments, backend, time, CompletionSettings.IntervalKey, interval, gate, (services, configuration) => services.AddPaymentsCompletion(configuration));

    public static Task<PaymentsHost> StartClearing(string payments, IBackendBooking? backend, TimeProvider time, string? interval = null, IBookingGate? gate = null) =>
        Start(payments, backend, time, ClearingSettings.IntervalKey, interval, gate, (services, configuration) => services.AddPaymentsClearing(configuration, backend is null ? null : _ => backend));

    /// <summary>Completion and clearing in one host, as bank-worker has them.</summary>
    public static Task<PaymentsHost> StartBoth(string payments, IBackendBooking backend, TimeProvider time, IBookingGate gate) =>
        Start(payments, backend, time, CompletionSettings.IntervalKey, "00:00:10", gate, (services, configuration) =>
            services.AddPaymentsCompletion(configuration).AddPaymentsClearing(configuration, _ => backend));

    private static async Task<PaymentsHost> Start(
        string payments, IBackendBooking? backend, TimeProvider time, string intervalKey, string? interval, IBookingGate? gate, Action<IServiceCollection, IConfiguration> addWork)
    {
        var values = new Dictionary<string, string?> { ["ConnectionStrings:Payments"] = payments };
        if (interval is not null)
        {
            values[intervalKey] = interval;
        }

        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(values);
        var logs = new ListLoggerProvider();
        builder.Logging.SetMinimumLevel(LogLevel.Debug).AddProvider(logs);
        builder.Services.AddSingleton(time);
        if (gate is not null)
        {
            builder.Services.AddSingleton(gate);
        }

        builder.Services.AddPayments(builder.Configuration, backend is null ? null : _ => backend);
        addWork(builder.Services, builder.Configuration);
        var host = builder.Build();
        await host.StartAsync();
        return new PaymentsHost(host, logs);
    }

    /// <summary>Waits until so many ticks have ended, and the worker waits for the next.</summary>
    public async Task WaitForTicks(int count)
    {
        await Until(() => Ticks >= count);
        await Task.Delay(100);
    }

    public static async Task Until(Func<bool> condition)
    {
        for (var waited = 0; !condition() && waited < 500; waited++)
        {
            await Task.Delay(20);
        }

        Assert.That(condition(), Is.True, "what the test waits for did not come about in 10 seconds");
    }

    /// <summary>Asks the host to stop, and gives back its end once the work has been told and has had a moment to stop at once.</summary>
    public async Task<Task> AskToStop()
    {
        var end = _host.StopAsync();
        await Task.Delay(300);
        return end;
    }

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync();
        _host.Dispose();
    }
}
