using Microsoft.Extensions.Logging;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>What taking an instruction gave (CH4 R13).</summary>
public abstract record TakingOutcome
{
    private TakingOutcome()
    {
    }

    /// <summary>The instruction has this answer, for good.</summary>
    public sealed record Answered(string PaymentId, PaymentAnswer Answer) : TakingOutcome;

    /// <summary>The corporate customer has used the instruction id with other content. Nothing changed.</summary>
    public sealed record UsedWithOtherContent : TakingOutcome;

    /// <summary>There is no answer yet. The same instruction may be sent again.</summary>
    public sealed record TryAgainLater : TakingOutcome;
}

/// <summary>The use case that takes a payment instruction (CH4 R17 to R22).</summary>
public sealed class InstructionTaking(ModuleContexts<PaymentsDbContext> contexts, TimeProvider time, ILogger<InstructionTaking> logger)
{
    public Task<TakingOutcome> Take(PaymentInstruction instruction, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        return Task.FromResult<TakingOutcome>(new TakingOutcome.TryAgainLater());
    }
}
