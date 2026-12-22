using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>What saying that an outward payment comes back gave (CH5 R12).</summary>
public abstract record ReturnOutcome
{
    private ReturnOutcome()
    {
    }

    /// <summary>The return is recorded, by this request or by the same one before it.</summary>
    public sealed record Recorded : ReturnOutcome;

    /// <summary>No instruction has the payment id.</summary>
    public sealed record UnknownPayment : ReturnOutcome;

    /// <summary>The payment id is a return instruction's: what it sent has gone back to its payer, and nothing sends it back again (CH6 R19).</summary>
    public sealed record NotAnOutwardPayment : ReturnOutcome;

    /// <summary>A return is recorded for the payment already, under another request id.</summary>
    public sealed record AlreadyReturned : ReturnOutcome;

    /// <summary>The payment has not left the bank: its instruction is received, accepted or rejected.</summary>
    public sealed record NotSent(string State) : ReturnOutcome;

    /// <summary>The request id was used for another return. Nothing changed.</summary>
    public sealed record RequestIdReused : ReturnOutcome;

    /// <summary>The store did not grant its locks. The same request may be sent again.</summary>
    public sealed record TryAgainLater : ReturnOutcome;
}

/// <summary>
/// The use case by which an operator says that an outward payment comes back (CH5 R12). It records the return, the booking of
/// its credit, and that the booking waits for a settlement window. A request that is answered with a no records nothing.
/// </summary>
public sealed class ReturnRecording(ModuleContexts<PaymentsDbContext> contexts, TimeProvider time, ILogger<ReturnRecording> logger)
{
    public async Task<ReturnOutcome> Record(RequestId requestId, string paymentId, ReturnReason reason, string operatorName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requestId);
        ArgumentNullException.ThrowIfNull(reason);
        var outcome = await contexts.RecordOnce(
            async (context, token) => await context.Returns.AsNoTracking().SingleOrDefaultAsync(row => row.RequestId == requestId.Text, token) is { } there
                ? (Outcome: string.Equals(there.PaymentId, paymentId, StringComparison.Ordinal) && string.Equals(there.ReturnReason, reason.Code, StringComparison.Ordinal)
                    ? new ReturnOutcome.Recorded()
                    : new ReturnOutcome.RequestIdReused(), IsNew: false)
                : await First(context, requestId, paymentId, reason, operatorName, token),
            cancellationToken);
        if (outcome is not UseCaseOutcome<(ReturnOutcome Outcome, bool IsNew)>.Done { Value: var (answer, isNew) })
        {
            logger.LogWarning("The return of the request {RequestId} could not be recorded now: the store did not grant its locks three times.", requestId.Text);
            return new ReturnOutcome.TryAgainLater();
        }

        if (answer is ReturnOutcome.RequestIdReused)
        {
            logger.LogWarning("{Operator} sent the request id {RequestId} again with another return. The return that has it is as it was.", operatorName, requestId.Text);
        }
        else if (isNew)
        {
            logger.LogInformation("Recorded that the payment {PaymentId} comes back, with {ReturnReason}, as {Operator} says.", paymentId, reason.Code, operatorName);
        }

        return answer;
    }

    /// <summary>
    /// A request id that no return has: the first no that holds, or the three rows of a return. The instruction stays sent
    /// until the credit is booked.
    /// </summary>
    private async Task<(ReturnOutcome Outcome, bool IsNew)> First(
        PaymentsDbContext context, RequestId requestId, string paymentId, ReturnReason reason, string operatorName, CancellationToken cancellationToken)
    {
        var state = await context.States.AsNoTracking().Where(row => row.PaymentId == paymentId).Select(row => row.State).SingleOrDefaultAsync(cancellationToken);
        if (state is null)
        {
            return (new ReturnOutcome.UnknownPayment(), false);
        }

        var instruction = await context.Instructions.AsNoTracking().SingleAsync(row => row.PaymentId == paymentId, cancellationToken);
        if (!ClearingStates.MayComeBack(instruction.Content()))
        {
            return (new ReturnOutcome.NotAnOutwardPayment(), false);
        }

        if (await context.Returns.AnyAsync(row => row.PaymentId == paymentId, cancellationToken))
        {
            return (new ReturnOutcome.AlreadyReturned(), false);
        }

        if (state != StoreWords.Sent)
        {
            return (new ReturnOutcome.NotSent(state), false);
        }

        var now = time.GetUtcNow();
        context.Returns.Add(new OutwardReturnRecord
        {
            PaymentId = paymentId,
            RequestId = requestId.Text,
            ReturnReason = reason.Code,
            RequestedBy = operatorName,
            RequestedAt = now,
        });
        context.AddWaitingCredit(new BookingRecord
        {
            BookingReference = PaymentIds.NewBookingReference().Text,
            PaymentId = paymentId,
            Direction = StoreWords.Of(Direction.Credit),
            RecordedAt = now,
        });
        await context.SaveChangesAsync(cancellationToken);
        return (new ReturnOutcome.Recorded(), true);
    }
}
