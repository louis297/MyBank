using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>Who brings an instruction to its answer.</summary>
public enum Answerer
{
    /// <summary>A request that sent the instruction.</summary>
    Request,

    /// <summary>Completion (CH4 R24).</summary>
    Completion,
}

/// <summary>Brings an instruction to its answer (CH4 R20 and R21).</summary>
public sealed class Answering(
    ModuleContexts<PaymentsDbContext> contexts, IBackendBooking? backend, TimeProvider time, IMeterFactory meters, ILogger<Answering> logger)
{
    public const string MeterName = "MyBank.Payments";
    public const string AnsweredCounter = "mybank.payments.instructions.answered";

    /// <summary>Whether there is a backend to ask (R48).</summary>
    public bool HasBackend => backend is not null;

    /// <summary>The name of the instruction lock (R20).</summary>
    public static string LockName(string paymentId) => "MyBank.Payments." + paymentId;

    /// <summary>The answer of the instruction, or null for "try again later".</summary>
    public Task<PaymentAnswer?> Answer(string paymentId, Answerer answerer, CancellationToken cancellationToken)
    {
        _ = (contexts, time, meters, logger);
        return Task.FromResult<PaymentAnswer?>(null);
    }
}
