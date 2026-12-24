using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>Listens to the meter of the new core (CL1 R23), of a meter factory of its own.</summary>
public sealed class EodMeter : IDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener _listener = new();
    private readonly List<(string Name, long Value, string? CalendarMode)> _recorded = [];

    public EodMeter()
    {
        Factory = _services.GetRequiredService<IMeterFactory>();
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == "MyBank.Core" && ReferenceEquals(instrument.Meter.Scope, Factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Keep(instrument, value, tags));
        _listener.SetMeasurementEventCallback<int>((instrument, value, tags, _) => Keep(instrument, value, tags));
        _listener.Start();
    }

    public IMeterFactory Factory { get; }

    /// <summary>How many business dates EOD has counted as closed.</summary>
    public long Closed => Of("mybank.core.business_dates.closed").Sum(row => row.Value);

    /// <summary>What was recorded for an instrument, in order.</summary>
    public IReadOnlyList<(string Name, long Value, string? CalendarMode)> Of(string name)
    {
        lock (_recorded)
        {
            return [.. _recorded.Where(row => row.Name == name)];
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
        _services.Dispose();
    }

    private void Keep(Instrument instrument, long value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
    {
        var mode = tags.ToArray().SingleOrDefault(tag => tag.Key == "calendarMode").Value as string;
        lock (_recorded)
        {
            _recorded.Add((instrument.Name, value, mode));
        }
    }
}
