using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>Listens to the meter of the new core, of a meter factory of its own.</summary>
public sealed class InterestMeterListener : IDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener _listener = new();
    private readonly List<(string Name, long Value, string? Occasion, string? Treatment)> _recorded = [];

    public InterestMeterListener()
    {
        Factory = _services.GetRequiredService<IMeterFactory>();
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == "MyBank.Core" && ReferenceEquals(instrument.Meter.Scope, Factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            var its = tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value as string);
            lock (_recorded)
            {
                _recorded.Add((instrument.Name, value, its.GetValueOrDefault("occasion"), its.GetValueOrDefault("treatment")));
            }
        });
        _listener.Start();
    }

    public IMeterFactory Factory { get; }

    /// <summary>What was recorded for an instrument, in order.</summary>
    public IReadOnlyList<(long Value, string? Occasion)> Of(string name)
    {
        lock (_recorded)
        {
            return [.. _recorded.Where(row => row.Name == name).Select(row => (row.Value, row.Occasion))];
        }
    }

    /// <summary>How many withholdings were counted, by the word of their treatment.</summary>
    public IReadOnlyDictionary<string, long> Withheld()
    {
        lock (_recorded)
        {
            return _recorded.Where(row => row.Name == InterestMeter.Withholdings).GroupBy(row => row.Treatment ?? "none").ToDictionary(its => its.Key, its => its.Sum(row => row.Value));
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
        _services.Dispose();
    }
}
