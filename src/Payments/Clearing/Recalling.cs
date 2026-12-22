using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>What recalling an inward payment gave (CH6 R23 to R25).</summary>
public abstract record RecallOutcome
{
    private RecallOutcome()
    {
    }

    /// <summary>The debit is booked: the inward payment has gone back. For good.</summary>
    public sealed record Recalled : RecallOutcome;

    /// <summary>The account did not hold the money, and nothing was booked. For good.</summary>
    public sealed record NotCovered : RecallOutcome;

    /// <summary>No inward payment has the id.</summary>
    public sealed record UnknownInwardPayment : RecallOutcome;

    /// <summary>The inward payment was recalled under another request id. The state is that of that recall's return debit.</summary>
    public sealed record AlreadyRecalled(string State) : RecallOutcome;

    /// <summary>The credit of the inward payment is not booked: it is waiting or settling.</summary>
    public sealed record NotArrived(string State) : RecallOutcome;

    /// <summary>The customer has sent the inward payment back.</summary>
    public sealed record AlreadyReturned : RecallOutcome;

    /// <summary>The request id was used for another inward payment. Nothing changed.</summary>
    public sealed record RequestIdReused : RecallOutcome;

    /// <summary>There is no outcome yet. The same request may be sent again.</summary>
    public sealed record TryAgainLater : RecallOutcome;
}

/// <summary>The use case by which an operator recalls an inward payment (CH6 R21 to R26).</summary>
public sealed class Recalling
{
    public const string AnsweredCounter = "mybank.payments.recalls.answered";

    /// <param name="contexts">The contexts of the payments module's store.</param>
    /// <param name="backend">The booking side of the backend, or null when the host has none (R36).</param>
    /// <param name="time">The clock of the times that are written.</param>
    /// <param name="meters">Makes the meter of the counter of R28.</param>
    /// <param name="logger">The log.</param>
    public Recalling(ModuleContexts<PaymentsDbContext> contexts, IBackendBooking? backend, TimeProvider time, IMeterFactory meters, ILogger<Recalling> logger) =>
        _ = (contexts, backend, time, meters, logger);

    /// <summary>The name of the recall lock (R24).</summary>
    public static string LockName(string inwardPaymentId) => "MyBank.Payments.Recall." + inwardPaymentId;

    /// <summary>Records the recall of an inward payment, or finds it, and brings it to its outcome.</summary>
    public Task<RecallOutcome> Recall(RequestId requestId, string inwardPaymentId, string operatorName, CancellationToken cancellationToken) =>
        Task.FromResult<RecallOutcome>(new RecallOutcome.TryAgainLater());
}
