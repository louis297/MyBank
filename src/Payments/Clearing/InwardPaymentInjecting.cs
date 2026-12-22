using Microsoft.Extensions.Logging;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>What injecting an inward payment gave (CH5 R10).</summary>
public abstract record InjectOutcome
{
    private InjectOutcome()
    {
    }

    /// <summary>The inward payment is recorded, by this request or by the same one before it.</summary>
    public sealed record Recorded(string InwardPaymentId) : InjectOutcome;

    /// <summary>The request id was used with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : InjectOutcome;

    /// <summary>The store did not grant its locks. The same request may be sent again.</summary>
    public sealed record TryAgainLater : InjectOutcome;
}

/// <summary>
/// The use case by which an operator injects an inward payment (CH5 R8 and R10). It records the payment, the booking of its
/// credit, and that the booking waits for a settlement window. It asks no backend.
/// </summary>
public sealed class InwardPaymentInjecting(ModuleContexts<PaymentsDbContext> contexts, TimeProvider time, ILogger<InwardPaymentInjecting> logger)
{
    public Task<InjectOutcome> Inject(RequestId requestId, InwardPayment payment, string operatorName, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        throw new NotImplementedException();
    }
}
