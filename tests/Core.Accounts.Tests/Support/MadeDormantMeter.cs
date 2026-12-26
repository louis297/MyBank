using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>Listens to the meter of the new core for accounts that EOD made dormant (PE5 R16), of a meter factory of its own.</summary>
public sealed class MadeDormantMeter : IDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener _listener = new();
    private long _counted;

    public MadeDormantMeter()
    {
        Factory = _services.GetRequiredService<IMeterFactory>();
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument is { Name: "mybank.core.accounts.made_dormant", Meter.Name: "MyBank.Core" } && ReferenceEquals(instrument.Meter.Scope, Factory))
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        _listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref _counted, value));
        _listener.Start();
    }

    public IMeterFactory Factory { get; }

    /// <summary>What the counter has gone up by.</summary>
    public long Counted => Interlocked.Read(ref _counted);

    public void Dispose()
    {
        _listener.Dispose();
        _services.Dispose();
    }
}
