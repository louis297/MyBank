using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Completion;

namespace MyBank.Payments.Clearing;

/// <summary>
/// Clearing in bank-worker (CH5 R14): the first tick is when the host has started, and the next begins one interval after
/// the one before it has ended. With no backend it runs no tick, which intake says for all of them (R34).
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

        try
        {
            await lifetime.Started(stoppingToken);
            while (true)
            {
                try
                {
                    await tick.Run(stoppingToken);
                }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(error, "A tick of clearing failed. The next tick goes on from what the store holds.");
                }

                logger.LogDebug("Clearing waits {Interval} for its next tick.", settings.Interval);
                await Task.Delay(settings.Interval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
