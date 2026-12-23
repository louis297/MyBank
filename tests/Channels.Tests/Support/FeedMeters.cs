using System.Diagnostics.Metrics;
using MyBank.Channels.Intake;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// Listens to what intake counts and measures with one meter factory: the counter of stops (CH2 R46), that of the jumps of the
/// business date (CH10 R33), and the gauges of a feed (CH7 R29). A gauge is read as an exporter reads it: one that is observed has the values that it has now.
/// </summary>
public sealed class FeedMeters : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly List<(long Value, string? Reason)> _stops = [];
    private readonly Dictionary<(Instrument Gauge, string Account), long> _gauges = [];
    private long _jumps;

    public FeedMeters(IMeterFactory factory)
    {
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
                else if (instrument.Name == BusinessDateTaking.JumpsCounter)
                {
                    _jumps += value;
                }
                else
                {
                    _gauges[(instrument, account ?? "no account")] = value;
                }
            }
        });
        _listener.Start();
    }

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

    /// <summary>How many jumps of the business date were counted.</summary>
    public long Jumps
    {
        get
        {
            lock (_stops)
            {
                return _jumps;
            }
        }
    }

    /// <summary>The value of a gauge for each account that it has one for.</summary>
    public IReadOnlyList<(string Account, long Value)> Gauge(string name)
    {
        lock (_stops)
        {
            foreach (var observed in _gauges.Keys.Where(key => key.Gauge.IsObservable).ToList())
            {
                _gauges.Remove(observed);
            }
        }

        _listener.RecordObservableInstruments();
        lock (_stops)
        {
            return [.. _gauges.Where(value => value.Key.Gauge.Name == name).Select(value => (value.Key.Account, value.Value))];
        }
    }

    public void Dispose() => _listener.Dispose();
}
