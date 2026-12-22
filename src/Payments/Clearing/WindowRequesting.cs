using Microsoft.Extensions.Logging;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>What asking for a settlement window gave (CH5 R11).</summary>
public abstract record RequestWindowOutcome
{
    private RequestWindowOutcome()
    {
    }

    /// <summary>The window is recorded, by this request or by the same one before it.</summary>
    public sealed record Recorded(int WindowNumber) : RequestWindowOutcome;

    /// <summary>The store did not grant its locks. The same request may be sent again.</summary>
    public sealed record TryAgainLater : RequestWindowOutcome;
}

/// <summary>
/// The use case by which an operator asks for a settlement window (CH5 R11). It records the window, and nothing else:
/// clearing carries it out, in bank-worker.
/// </summary>
public sealed class WindowRequesting(ModuleContexts<PaymentsDbContext> contexts, TimeProvider time, ILogger<WindowRequesting> logger)
{
    public Task<RequestWindowOutcome> Request(RequestId requestId, string operatorName, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        throw new NotImplementedException();
    }
}
