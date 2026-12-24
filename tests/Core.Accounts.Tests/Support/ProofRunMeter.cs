using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>Listens to the meter of the new core for proof runs (CL6 R13), of a meter factory of its own.</summary>
public sealed class ProofRunMeter : IDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener _listener = new();
    private readonly List<(long Value, string? Books)> _recorded = [];

    public ProofRunMeter()
    {
        Factory = _services.GetRequiredService<IMeterFactory>();
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument is { Name: "mybank.core.proof_runs", Meter.Name: "MyBank.Core" } && ReferenceEquals(instrument.Meter.Scope, Factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            var books = tags.ToArray().SingleOrDefault(tag => tag.Key == "books").Value as string;
            lock (_recorded)
            {
                _recorded.Add((value, books));
            }
        });
        _listener.Start();
    }

    public IMeterFactory Factory { get; }

    /// <summary>What was added to the counter, in order.</summary>
    public IReadOnlyList<(long Value, string? Books)> Recorded
    {
        get
        {
            lock (_recorded)
            {
                return [.. _recorded];
            }
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
        _services.Dispose();
    }
}
