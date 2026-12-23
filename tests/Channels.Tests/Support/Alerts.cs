using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Channels.Intake;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// The alerts of one test: a logger the test reads, and a meter factory of its own, so that the counter it listens to
/// counts its own feeds and no other test's. It listens to the gauges of a feed too (CH7 R29).
/// </summary>
public sealed class Alerts : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly FeedMeters _meters;

    public Alerts()
    {
        _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var factory = _services.GetRequiredService<IMeterFactory>();
        Feed = new FeedAlerts(Log, factory);
        _meters = new FeedMeters(factory);
    }

    public ListLogger<FeedAlerts> Log { get; } = new();

    public FeedAlerts Feed { get; }

    /// <summary>What the counter of stops counted, with the reason of each.</summary>
    public IReadOnlyList<(long Value, string? Reason)> Stops => _meters.Stops;

    /// <summary>The value of a gauge for each account that it has one for.</summary>
    public IReadOnlyList<(string Account, long Value)> Gauge(string name) => _meters.Gauge(name);

    /// <summary>Alerts that nobody reads.</summary>
    public static FeedAlerts Quiet() =>
        new(NullLogger<FeedAlerts>.Instance, new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

    public void Dispose()
    {
        _meters.Dispose();
        _services.Dispose();
    }
}
