using System.Diagnostics.Metrics;

namespace MyBank.Payments.Tests.Support;

/// <summary>Listens to the counter of recalls that got their outcome (CH6 R28), of one meter factory.</summary>
public sealed class RecallMeter : IDisposable
{
    private readonly MeterListener _listener = new();
    private readonly List<(long Value, string? Outcome)> _counted = [];

    public RecallMeter(IMeterFactory factory)
    {
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == "MyBank.Payments" && instrument.Name == "mybank.payments.recalls.answered" && ReferenceEquals(instrument.Meter.Scope, factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            var outcome = tags.ToArray().Single().Value as string;
            lock (_counted)
            {
                _counted.Add((value, outcome));
            }
        });
        _listener.Start();
    }

    /// <summary>What was counted: by how much, and the one attribute.</summary>
    public IReadOnlyList<(long Value, string? Outcome)> Counted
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
