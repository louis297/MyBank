using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>
/// Clearing in bank-worker (CH5 R14): the first tick is when the host has started, and the next begins one interval after
/// the one before it has ended. When the host is asked to stop, the step that is under way comes to its end, and no other is
/// begun. With no backend it runs no tick, which intake says for all of them (R34).
/// </summary>
public sealed class ClearingWorker(
    ClearingTick tick, ClearingSettings settings, TimeProvider time, IHostApplicationLifetime lifetime, ILogger<ClearingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!tick.HasBackend)
        {
            return;
        }

        await using var stop = new StopOfWork(stoppingToken, lifetime, time);
        try
        {
            await lifetime.Started(stop.Asked);
            while (true)
            {
                try
                {
                    await tick.Run(stop.Asked, stop.Overdue);
                }
                // A failure is logged also once the host was asked to stop. Only the stop itself is not one: the wait below ends the work then.
                catch (Exception error) when (error is not OperationCanceledException || !stop.Asked.IsCancellationRequested)
                {
                    logger.LogError(error, "A tick of clearing failed. The next tick goes on from what the store holds.");
                }

                logger.LogDebug("Clearing waits {Interval} for its next tick.", settings.Interval);
                await Task.Delay(settings.Interval, time, stop.Asked);
            }
        }
        catch (OperationCanceledException) when (stop.Asked.IsCancellationRequested)
        {
        }
    }
}
