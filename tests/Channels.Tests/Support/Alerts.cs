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
    private readonly MeterListener _listener = new();
    private readonly List<(long Value, string? Reason)> _stops = [];
    private readonly Dictionary<(string Gauge, string Account), long> _gauges = [];

    public Alerts()
    {
        _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var factory = _services.GetRequiredService<IMeterFactory>();
        Feed = new FeedAlerts(Log, factory);
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == FeedAlerts.MeterName && ReferenceEquals(instrument.Meter.Scope, factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            string? reason = null;
            string? account = null;
            foreach (var tag in tags)
            {
                reason = tag.Key == "reason" ? tag.Value as string : reason;
                account = tag.Key == "account" ? tag.Value as string : account;
            }

            lock (_stops)
            {
                if (instrument.Name == FeedAlerts.StopsCounter)
                {
                    _stops.Add((value, reason));
                }
                else
                {
                    _gauges[(instrument.Name, account ?? "no account")] = value;
                }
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

    /// <summary>The last value of a gauge for each account.</summary>
    public IReadOnlyList<(string Account, long Value)> Gauge(string name)
    {
        lock (_stops)
        {
            return [.. _gauges.Where(value => value.Key.Gauge == name).Select(value => (value.Key.Account, value.Value))];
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
