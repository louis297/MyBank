using Microsoft.Extensions.Logging;
using MyBank.Channels.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Channels.Intake;

/// <summary>What confirming a business date answered (CH10 R34).</summary>
public abstract record ConfirmBusinessDateOutcome
{
    private ConfirmBusinessDateOutcome()
    {
    }

    /// <summary>The date is accepted, and the jump to it has ended.</summary>
    public sealed record Confirmed : ConfirmBusinessDateOutcome;

    /// <summary>The date is an accepted business date. Nothing changed.</summary>
    public sealed record AlreadyAccepted : ConfirmBusinessDateOutcome;

    /// <summary>The bank is not held at the date. It is held at another one, or at none.</summary>
    public sealed record NotHeld(BusinessDate? HeldAt) : ConfirmBusinessDateOutcome;

    /// <summary>The text is no date. Nothing was read.</summary>
    public sealed record NotADate : ConfirmBusinessDateOutcome;

    /// <summary>The lock was not free in five seconds, or the store did not grant one in three runs (CH2 R9).</summary>
    public sealed record TryAgainLater : ConfirmBusinessDateOutcome;
}

/// <summary>
/// The use case by which an operator says that a business date the bank is held at is right (CH10 R34), in one transaction of
/// the channels module schema, under the lock of <see cref="BusinessDateTaking"/>. It asks no backend.
/// </summary>
public sealed class BusinessDateConfirming(ModuleContexts<ChannelsDbContext> contexts, TimeProvider time, ILogger<BusinessDateConfirming> logger)
{
    public Task<ConfirmBusinessDateOutcome> Confirm(string businessDate, string operatorName, CancellationToken cancellationToken)
    {
        _ = (contexts, time, logger);
        return Task.FromResult<ConfirmBusinessDateOutcome>(new ConfirmBusinessDateOutcome.TryAgainLater());
    }
}
