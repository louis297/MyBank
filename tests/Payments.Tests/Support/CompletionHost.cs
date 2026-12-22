using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Channels.Tests.Support;
using MyBank.Payments.Completion;

namespace MyBank.Payments.Tests.Support;

/// <summary>Completion, composed as bank-worker composes it, into a small host of the test's.</summary>
internal sealed class CompletionHost : IAsyncDisposable
{
    /// <summary>What the worker says when a tick has ended.</summary>
    private const string TickEnded = "for its next tick";

    private readonly IHost _host;

    private CompletionHost(IHost host, ListLoggerProvider logs)
    {
        _host = host;
        Logs = logs;
    }

    public ListLoggerProvider Logs { get; }

    /// <summary>How many ticks have ended.</summary>
    public int Ticks => Logs.Entries.Count(entry => entry.Message.Contains(TickEnded, StringComparison.Ordinal));

    public static async Task<CompletionHost> Start(string payments, IBackendBooking? backend, TimeProvider time, string? interval = null)
    {
        var values = new Dictionary<string, string?> { ["ConnectionStrings:Payments"] = payments };
        if (interval is not null)
        {
            values[CompletionSettings.IntervalKey] = interval;
        }

        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(values);
        var logs = new ListLoggerProvider();
        builder.Logging.SetMinimumLevel(LogLevel.Debug).AddProvider(logs);
        builder.Services.AddSingleton(time);
        builder.Services.AddPayments(builder.Configuration, backend is null ? null : _ => backend);
        builder.Services.AddPaymentsCompletion(builder.Configuration);
        var host = builder.Build();
        await host.StartAsync();
        return new CompletionHost(host, logs);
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

    public async ValueTask DisposeAsync()
    {
        await _host.StopAsync();
        _host.Dispose();
    }
}
