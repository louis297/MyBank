using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Completion;

/// <summary>
/// Completion in bank-worker (CH4 R24): at each tick it brings to an answer the instructions that have been received for
/// one interval at least and have none, the oldest first, one after the other. The first tick is when the host has
/// started; the next begins one interval after the one before it has ended. An instruction that gets no answer is taken
/// up again at the next tick, for as long as it takes. With no backend it runs no tick, which intake says for both (R48).
/// </summary>
public sealed class CompletionWorker(
    ModuleContexts<PaymentsDbContext> contexts,
    Answering answering,
    CompletionSettings settings,
    TimeProvider time,
    IHostApplicationLifetime lifetime,
    ILogger<CompletionWorker> logger) : BackgroundService
{
    /// <summary>How many instructions one tick takes up at most.</summary>
    public const int MostInATick = 100;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!answering.HasBackend)
        {
            return;
        }

        try
        {
            await lifetime.Started(stoppingToken);
            while (true)
            {
                await Tick(stoppingToken);
                logger.LogDebug("Completion waits {Interval} for its next tick.", settings.Interval);
                await Task.Delay(settings.Interval, time, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task Tick(CancellationToken stoppingToken)
    {
        List<string> unanswered;
        try
        {
            var before = time.GetUtcNow() - settings.Interval;
            await using var context = contexts.Create();
            unanswered = await context.States.AsNoTracking()
                .Where(row => row.State == StoreWords.Received && row.Since <= before)
                .OrderBy(row => row.Since).ThenBy(row => row.PaymentId)
                .Take(MostInATick)
                .Select(row => row.PaymentId)
                .ToListAsync(stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(error, "Completion could not read the instructions that have no answer. The next tick tries again.");
            return;
        }

        foreach (var paymentId in unanswered)
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                await answering.Answer(paymentId, Answerer.Completion, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Completion failed on the payment {PaymentId}. The next tick takes it up again.", paymentId);
            }
        }
    }
}
