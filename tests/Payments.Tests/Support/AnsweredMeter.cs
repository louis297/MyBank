using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace MyBank.Payments.Tests.Support;

/// <summary>Listens to the counter of answers written (CH4 R25), of a meter factory of its own.</summary>
public sealed class AnsweredMeter : IDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener _listener = new();
    private readonly List<(long Value, string? Answer, string? Writer)> _answered = [];

    public AnsweredMeter()
    {
        Factory = _services.GetRequiredService<IMeterFactory>();
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Name == "MyBank.Payments" && instrument.Name == "mybank.payments.instructions.answered" && ReferenceEquals(instrument.Meter.Scope, Factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            var named = tags.ToArray().ToDictionary(tag => tag.Key, tag => tag.Value as string);
            lock (_answered)
            {
                _answered.Add((value, named.GetValueOrDefault("answer"), named.GetValueOrDefault("writer")));
            }
        });
        _listener.Start();
    }

    public IMeterFactory Factory { get; }

    /// <summary>What was counted, with the answer and who wrote it.</summary>
    public IReadOnlyList<(long Value, string? Answer, string? Writer)> Answered
    {
        get
        {
            lock (_answered)
            {
                return [.. _answered];
            }
        }
    }

    public void Dispose()
    {
        _listener.Dispose();
        _services.Dispose();
    }
}
