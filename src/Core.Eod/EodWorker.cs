using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Runs;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;

namespace MyBank.Core.Eod;

/// <summary>
/// EOD in bank-worker (CL1 R20): the first tick is when the host has started, and the next begins one interval after the one before
/// it has ended. When the host is asked to stop, the step that is under way comes to its end, and no other is begun. It needs no
/// backend.
/// </summary>
public sealed class EodWorker(
    EodTick tick, EodSettings settings, BusinessDateReading reading, RunReading runs, TimeProvider time, IHostApplicationLifetime lifetime, ILogger<EodWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var stop = new StopOfWork(stoppingToken, lifetime, time);
        try
        {
            await lifetime.Started(stop.Asked);
            var isFirst = true;
            while (true)
            {
                try
                {
                    if (isFirst)
                    {
                        await SayWhereTheCoreStands(stop.Overdue);
                        isFirst = false;
                    }

                    await tick.Run(stop.Asked, stop.Overdue);
                }
                // A failure is logged also once the host was asked to stop. Only the stop itself is not one: the wait below ends the work then.
                catch (Exception error) when (error is not OperationCanceledException || !stop.Asked.IsCancellationRequested)
                {
                    logger.LogError(error, "A tick of EOD failed. The next tick goes on from what the store holds.");
                }

                logger.LogDebug("EOD waits {Interval} for its next tick.", settings.Interval);
                await Task.Delay(settings.Interval, time, stop.Asked);
            }
        }
        catch (OperationCanceledException) when (stop.Asked.IsCancellationRequested)
        {
        }
    }

    private async Task SayWhereTheCoreStands(CancellationToken cancellationToken)
    {
        if ((await reading.Picture(cancellationToken)).Current is not { } current)
        {
            logger.LogInformation("The new core has no business date.");
            return;
        }

        var (state, mode) = (StoreWords.Of(current.State), StoreWords.Of(current.First.Mode));
        if (current.State != BusinessDateState.Closing || await runs.Read(current.Date, cancellationToken) is not { } run)
        {
            logger.LogInformation("The new core's business date is {BusinessDate}, {State}, with the calendar mode {CalendarMode}.", current.Date, state, mode);
        }
        else if (runs.StandsAt(run) is { } step)
        {
            logger.LogInformation(
                "The new core's business date is {BusinessDate}, {State}, with the calendar mode {CalendarMode}. Its run stands at the step {Step}.", current.Date, state, mode, step.Step);
        }
        else
        {
            logger.LogInformation(
                "The new core's business date is {BusinessDate}, {State}, with the calendar mode {CalendarMode}. Every step of its run has ended.", current.Date, state, mode);
        }
    }
}
