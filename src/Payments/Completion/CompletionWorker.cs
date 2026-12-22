using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Clearing;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Completion;

/// <summary>
/// Completion in bank-worker (CH4 R24): at each tick it brings to an answer the instructions that have been received for
/// one interval at least and have none, the oldest first, one after the other. The first tick is when the host has
/// started; the next begins one interval after the one before it has ended. An instruction that gets no answer is taken
/// up again at the next tick, for as long as it takes. After the instructions it does the same for the recalls that have no
/// outcome (CH6 R27). With no backend it runs no tick, which intake says for both (R48).
/// </summary>
public sealed class CompletionWorker(
    ModuleContexts<PaymentsDbContext> contexts,
    Answering answering,
    Recalling recalling,
    CompletionSettings settings,
    TimeProvider time,
    IHostApplicationLifetime lifetime,
    ILogger<CompletionWorker> logger) : BackgroundService
{
    /// <summary>How many instructions one tick takes up at most, and how many recalls.</summary>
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
        await TakeUp(
            "instruction",
            (context, before, token) => context.States.AsNoTracking()
                .Where(row => row.State == StoreWords.Received && row.Since <= before)
                .OrderBy(row => row.Since).ThenBy(row => row.PaymentId)
                .Take(MostInATick)
                .Select(row => row.PaymentId)
                .ToListAsync(token),
            (paymentId, token) => answering.Answer(paymentId, Answerer.Completion, token),
            stoppingToken);
        await TakeUp(
            "recall",

            // The debit of a recall is a booking of the inward payment itself. That of a return instruction is one of the instruction.
            (context, before, token) => context.ReturnDebits.AsNoTracking()
                .Where(debit => debit.State == StoreWords.Asking && debit.Since <= before
                    && context.Bookings.Any(booking => booking.BookingReference == debit.BookingReference && booking.InwardPaymentId != null))
                .OrderBy(debit => debit.Since).ThenBy(debit => debit.InwardPaymentId)
                .Take(MostInATick)
                .Select(debit => debit.InwardPaymentId)
                .ToListAsync(token),
            (inwardPaymentId, token) => recalling.Finish(inwardPaymentId, Answerer.Completion, token),
            stoppingToken);
    }

    /// <summary>
    /// Takes up what has waited for one interval at least, one after the other. A failure, of the read or on one of them, is
    /// logged, and ends neither the tick nor the host.
    /// </summary>
    /// <param name="what">What is taken up, for the log.</param>
    /// <param name="read">Reads the ids of those that have waited since a time or longer.</param>
    /// <param name="finish">Brings the one with the id to its end.</param>
    /// <param name="stoppingToken">Ends the tick.</param>
    private async Task TakeUp(
        string what, Func<PaymentsDbContext, DateTimeOffset, CancellationToken, Task<List<string>>> read, Func<string, CancellationToken, Task> finish, CancellationToken stoppingToken)
    {
        List<string> waiting;
        try
        {
            await using var context = contexts.Create();
            waiting = await read(context, time.GetUtcNow() - settings.Interval, stoppingToken);
        }
        catch (Exception error) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(error, "Completion could not read each {What} that waits. The next tick tries again.", what);
            return;
        }

        foreach (var id in waiting)
        {
            stoppingToken.ThrowIfCancellationRequested();
            try
            {
                await finish(id, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Completion failed on the {What} of the payment {PaymentId}. The next tick takes it up again.", what, id);
            }
        }
    }
}
