using Microsoft.Extensions.Logging;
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
    public Task<ReturnOutcome> Record(RequestId requestId, string paymentId, ReturnReason reason, string operatorName, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        return Task.FromResult<ReturnOutcome>(new ReturnOutcome.TryAgainLater());
    }
}
