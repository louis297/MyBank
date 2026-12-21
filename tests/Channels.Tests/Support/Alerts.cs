using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Channels.Intake;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// The alerts of one test: a logger the test reads, and a meter factory of its own, so that the counter it listens to
/// counts its own feeds and no other test's.
/// </summary>
public sealed class Alerts : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MeterListener _listener = new();
    private readonly List<(long Value, string? Reason)> _stops = [];

    public Alerts()
    {
        _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var factory = _services.GetRequiredService<IMeterFactory>();
        Feed = new FeedAlerts(Log, factory);
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == FeedAlerts.MeterName && instrument.Name == FeedAlerts.StopsCounter && ReferenceEquals(instrument.Meter.Scope, factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            string? reason = null;
            foreach (var tag in tags)
            {
                if (tag.Key == "reason")
                {
                    reason = tag.Value as string;
                }
            }

            lock (_stops)
            {
                _stops.Add((value, reason));
            }
        });
        _listener.Start();
    }

    public ListLogger<FeedAlerts> Log { get; } = new();

    public FeedAlerts Feed { get; }

    /// <summary>What the counter of stops counted, with the reason of each.</summary>
    public IReadOnlyList<(long Value, string? Reason)> Stops
    {
        get
        {
            lock (_stops)
            {
                return [.. _stops];
            }
        }
    }

    /// <summary>Alerts that nobody reads.</summary>
    public static FeedAlerts Quiet() =>
        new(NullLogger<FeedAlerts>.Instance, new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());

    public void Dispose()
    {
        _listener.Dispose();
        _services.Dispose();
    }
}
