using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>What bank-api's return route hands to (CH6 R11).</summary>
public interface IReturnTaking
{
    /// <summary>Takes a return instruction.</summary>
    /// <param name="instruction">What the client sent.</param>
    /// <param name="returnOfBooking">The booking reference that the entry carries, or null when there is no such entry or it carries none.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    Task<TakingOutcome> Take(ReturnInstruction instruction, BookingReference? returnOfBooking, CancellationToken cancellationToken);
}

/// <summary>The use case that takes a return instruction (CH6 R13 to R17).</summary>
public sealed class ReturnTaking(ModuleContexts<PaymentsDbContext> contexts, Answering answering, TimeProvider time, ILogger<ReturnTaking> logger) : IReturnTaking
{
    public Task<TakingOutcome> Take(ReturnInstruction instruction, BookingReference? returnOfBooking, CancellationToken cancellationToken)
    {
        _ = (contexts, answering, time, logger);
        return Task.FromResult<TakingOutcome>(new TakingOutcome.TryAgainLater());
    }
}
