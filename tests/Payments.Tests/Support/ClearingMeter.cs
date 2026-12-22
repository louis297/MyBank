using System.Diagnostics.Metrics;

namespace MyBank.Payments.Tests.Support;

/// <summary>Listens to the two counters of clearing (CH5 R23), of one meter factory.</summary>
public sealed class ClearingMeter : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly List<(string Name, long Value, string? Kind)> _counted = [];

    public ClearingMeter(IMeterFactory factory)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == "MyBank.Payments" && instrument.Name.StartsWith("mybank.payments.clearing.", StringComparison.Ordinal) && ReferenceEquals(instrument.Meter.Scope, factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            var kind = tags.ToArray().SingleOrDefault(tag => tag.Key == "kind").Value as string;
            lock (_counted)
            {
                _counted.Add((instrument.Name["mybank.payments.clearing.".Length..], value, kind));
            }
        });
        _listener.Start();
    }

    /// <summary>What was counted: the counter, by how much, and the kind of booking.</summary>
    public IReadOnlyList<(string Name, long Value, string? Kind)> Counted
    {
        get
        {
            lock (_counted)
            {
                return [.. _counted];
            }
        }
    }

    public void Dispose() => _listener.Dispose();
}
