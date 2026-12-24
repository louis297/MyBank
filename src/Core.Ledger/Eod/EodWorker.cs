using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Eod;

/// <summary>
/// EOD in bank-worker (CL1 R20): the first tick is when the host has started, and the next begins one interval after the one before
/// it has ended. When the host is asked to stop, the step that is under way comes to its end, and no other is begun. It needs no
/// backend.
/// </summary>
public sealed class EodWorker(
    EodTick tick, EodSettings settings, BusinessDateReading reading, TimeProvider time, IHostApplicationLifetime lifetime, ILogger<EodWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        throw new NotImplementedException($"{tick} {settings} {reading} {time} {lifetime} {logger}");
}
