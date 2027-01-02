using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Completion;

/// <summary>
/// Completion in bank-worker (CH4 R24): at each tick it brings to an answer the instructions that have been received for
/// one interval at least and have none, one after the other: a hundred at most, on from the one that it took up last, and round
/// again from the oldest (CH11 R7). The first tick is when the host has started; the next begins one interval after the one
/// before it has ended. An instruction that gets no answer is taken up again in each round, for as long as it takes. After the
/// instructions it does the same for the recalls that have no outcome (CH6 R27), which have a round of their own (CH11 R8). When
/// the host is asked to stop, the one that is under way comes to its end, and no other is taken up.
/// With no backend it runs no tick, which intake says for both (R48), and a tick that finds the booking gate closed takes nothing up (CO2 R17).
/// </summary>
public sealed class CompletionWorker(
    ModuleContexts<PaymentsDbContext> contexts,
    Answering answering,
    Recalling recalling,
    IBookingGate gate,
    CompletionSettings settings,
    TimeProvider time,
    IHostApplicationLifetime lifetime,
    ILogger<CompletionWorker> logger) : BackgroundService
{
    /// <summary>How many instructions one tick takes up at most, and how many recalls.</summary>
    public const int MostInATick = 100;

    // The place of each round is in the memory of the worker alone: one that starts begins at the oldest.
    private readonly PlaceOf _instructions = new();
    private readonly PlaceOf _recalls = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!answering.HasBackend)
        {
            return;
        }

        await using var stop = new StopOfWork(stoppingToken, lifetime, time);
        try
        {
            await lifetime.Started(stop.Asked);
            while (true)
            {
                await Tick(stop);
                logger.LogDebug("Completion waits {Interval} for its next tick.", settings.Interval);
                await Task.Delay(settings.Interval, time, stop.Asked);
            }
        }
        catch (OperationCanceledException) when (stop.Asked.IsCancellationRequested)
        {
        }
    }

    private async Task Tick(StopOfWork stop)
    {
        if (!await MayBook(stop.Asked))
        {
            return;
        }

        await TakeUp(
            "instruction",
            (context, before) => context.States.AsNoTracking()
                .Where(row => row.State == StoreWords.Received && row.Since <= before)
                .Select(row => new Waiting { Since = row.Since, PaymentId = row.PaymentId }),
            _instructions,
            (paymentId, token) => answering.Answer(paymentId, Answerer.Completion, token),
            stop);
        await TakeUp(
            "recall",

            // The debit of a recall is a booking of the inward payment itself. That of a return instruction is one of the instruction.
            (context, before) => context.ReturnDebits.AsNoTracking()
                .Where(debit => debit.State == StoreWords.Asking && debit.Since <= before
                    && context.Bookings.Any(booking => booking.BookingReference == debit.BookingReference && booking.InwardPaymentId != null))
                .Select(debit => new Waiting { Since = debit.Since, PaymentId = debit.InwardPaymentId }),
            _recalls,
            (inwardPaymentId, token) => recalling.Finish(inwardPaymentId, Answerer.Completion, token),
            stop);
    }

    /// <summary>Whether the booking gate is open. One that cannot be asked ends the tick, as a read that fails does, and not the host.</summary>
    private async Task<bool> MayBook(CancellationToken asked)
    {
        try
        {
            return await gate.IsOpen(asked);
        }
        catch (Exception error) when (error is not OperationCanceledException || !asked.IsCancellationRequested)
        {
            logger.LogError(error, "Completion could not ask whether the bank may book now. The next tick tries again.");
            return false;
        }
    }

    /// <summary>
    /// Takes up what has waited for one interval at least, one after the other, on from the place and round again. A failure, of the
    /// read or on one of them, is logged, and ends neither the tick nor the host.
    /// </summary>
    /// <param name="what">What is taken up, for the log.</param>
    /// <param name="waiting">Those that have waited since a time or longer.</param>
    /// <param name="place">The one that was taken up last, which this moves on.</param>
    /// <param name="finish">Brings the one with the id to its end.</param>
    /// <param name="stop">Ends the tick once the one that is under way has come to its end.</param>
    private async Task TakeUp(
        string what, Func<PaymentsDbContext, DateTimeOffset, IQueryable<Waiting>> waiting, PlaceOf place, Func<string, CancellationToken, Task> finish, StopOfWork stop)
    {
        IReadOnlyList<Waiting> taken;
        try
        {
            await using var context = contexts.Create();
            taken = await FromThePlace(waiting(context, time.GetUtcNow() - settings.Interval), place.Last, stop.Asked);
        }
        // A failure is logged also once the host was asked to stop. Only the stop itself is not one: what follows ends the work then.
        catch (Exception error) when (error is not OperationCanceledException || !stop.Asked.IsCancellationRequested)
        {
            logger.LogError(error, "Completion could not read each {What} that waits. The next tick tries again.", what);
            return;
        }

        foreach (var one in taken)
        {
            stop.Asked.ThrowIfCancellationRequested();
            place.Last = one;
            try
            {
                await finish(one.PaymentId, stop.Overdue);
            }
            catch (Exception error) when (error is not OperationCanceledException || !stop.Overdue.IsCancellationRequested)
            {
                logger.LogError(error, "Completion failed on the {What} of the payment {PaymentId}. A later tick takes it up again.", what, one.PaymentId);
            }
        }
    }

    /// <summary>
    /// What one tick takes up. The order is by the time since which each waits, and then by its id. Those after the place are read
    /// first, and those up to it only when a tick has room for them.
    /// </summary>
    private static async Task<IReadOnlyList<Waiting>> FromThePlace(IQueryable<Waiting> waiting, Waiting? last, CancellationToken cancellationToken)
    {
        if (last is not { Since: var since, PaymentId: var id })
        {
            return Round.Of(await First(waiting), [], MostInATick);
        }

        // The first condition of each follows from the second. With it SQL Server can begin at the place in the index by state and time.
        var after = await First(waiting.Where(one => one.Since >= since && (one.Since > since || string.Compare(one.PaymentId, id) > 0)));
        var upToThePlace = after.Count == MostInATick
            ? []
            : await First(waiting.Where(one => one.Since <= since && (one.Since < since || string.Compare(one.PaymentId, id) <= 0)));
        return Round.Of(after, upToThePlace, MostInATick);

        Task<List<Waiting>> First(IQueryable<Waiting> some) =>
            some.OrderBy(one => one.Since).ThenBy(one => one.PaymentId).Take(MostInATick).ToListAsync(cancellationToken);
    }

    /// <summary>One that waits: since when, and the id of its payment. These two are its place in the order.</summary>
    private sealed record Waiting
    {
        public required DateTimeOffset Since { get; init; }

        public required string PaymentId { get; init; }
    }

    /// <summary>The place of a round: the one that was taken up last, or none before the first.</summary>
    private sealed class PlaceOf
    {
        public Waiting? Last { get; set; }
    }
}
