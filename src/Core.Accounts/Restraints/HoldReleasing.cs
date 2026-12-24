using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What releasing a hold gave (CL5 R12).</summary>
public abstract record ReleaseHoldOutcome
{
    private ReleaseHoldOutcome()
    {
    }

    /// <summary>The money is no longer set aside.</summary>
    public sealed record Released : ReleaseHoldOutcome;

    /// <summary>The hold was released before. Nothing changed: the release that is there keeps its reason and its name.</summary>
    public sealed record AlreadyReleased : ReleaseHoldOutcome;

    /// <summary>No hold has the id.</summary>
    public sealed record UnknownHold : ReleaseHoldOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : ReleaseHoldOutcome;
}

/// <summary>
/// The use case that releases a hold (CL5 R12), in whole. Nothing of the account refuses it, as it takes nothing from the account. It is
/// harmless to repeat by what it asks for: that this hold is released.
/// </summary>
public sealed class HoldReleasing(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<HoldReleasing> logger)
{
    /// <summary>Releases a hold.</summary>
    public Task<ReleaseHoldOutcome> Release(HoldId hold, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        _ = (transactions, taking, time, logger);
        throw new NotImplementedException();
    }
}
