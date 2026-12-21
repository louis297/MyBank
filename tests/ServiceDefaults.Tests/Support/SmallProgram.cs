using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.ServiceDefaults;

namespace MyBank.ServiceDefaults.Tests.Support;

/// <summary>
/// A small web program of the test's own, with ServiceDefaults and a name the test gives it, listening on a port
/// of the loopback interface and called in process (SK3, Test list).
/// </summary>
public sealed class SmallProgram : IAsyncDisposable
{
    private readonly WebApplication _app;
    private bool _stopped;

    private SmallProgram(WebApplication app, CapturedLogs logs, Uri address)
    {
        _app = app;
        Logs = logs;
        Client = new HttpClient { BaseAddress = address };
    }

    public HttpClient Client { get; }

    /// <summary>The program's services, for a test that records on a meter of the program.</summary>
    public IServiceProvider Services => _app.Services;

    public CapturedLogs Logs { get; }

    public static async Task<SmallProgram> Start(string name, IReadOnlyDictionary<string, string?> configuration, Action<WebApplicationBuilder>? add = null)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Configuration.AddInMemoryCollection(configuration);
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        var logs = new CapturedLogs();
        builder.Logging.AddProvider(logs);

        builder.AddServiceDefaults(name);
        add?.Invoke(builder);

        var app = builder.Build();
        app.MapDefaultEndpoints();
        await app.StartAsync();
        return new SmallProgram(app, logs, new Uri(app.Urls.Single()));
    }

    /// <summary>The module connection strings of a test database, as configuration.</summary>
    public static Dictionary<string, string?> ModuleConnectionStrings(string core, string channels, string payments) => new()
    {
        ["ConnectionStrings:Core"] = core,
        ["ConnectionStrings:Channels"] = channels,
        ["ConnectionStrings:Payments"] = payments,
    };

    /// <summary>Stops the program, as a host is stopped: telemetry it holds is sent before it returns.</summary>
    public async Task Stop()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Stop();
    }
}

/// <summary>Every entry a program logged, with its level and category.</summary>
public sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<Entry> _entries = new();

    public IReadOnlyList<Entry> Entries => [.. _entries];

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose()
    {
    }

    public sealed record Entry(LogLevel Level, string Category, string Message);

    private sealed class Logger(CapturedLogs owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner._entries.Enqueue(new Entry(logLevel, category, formatter(state, exception)));
    }
}
