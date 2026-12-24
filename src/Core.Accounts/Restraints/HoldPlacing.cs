using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What placing a hold gave (CL5 R11).</summary>
public abstract record PlaceHoldOutcome
{
    private PlaceHoldOutcome()
    {
    }

    /// <summary>The money is set aside from now on.</summary>
    public sealed record Placed(HoldId Id) : PlaceHoldOutcome;

    /// <summary>The request id placed this hold, with the same content. Nothing changed, whatever has become of the hold since.</summary>
    public sealed record AlreadyPlaced(HoldId Id) : PlaceHoldOutcome;

    /// <summary>The request id placed a hold with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : PlaceHoldOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(RestraintRefusal Reason) : PlaceHoldOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : PlaceHoldOutcome;
}

/// <summary>
/// The use case that sets money of an account aside by a hold (CL5 R11). Nothing is posted: the hold lowers what the account has available,
/// for as long as it is in place, and the ledger is told nothing. It is harmless to repeat by its request id, on any later day and whatever
/// the state of the business date.
/// </summary>
public sealed class HoldPlacing(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<HoldPlacing> logger)
{
    /// <summary>Places a hold. Throws when the money is not above zero.</summary>
    public Task<PlaceHoldOutcome> Place(
        RequestId request, AccountNumber account, Money money, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        _ = (transactions, taking, time, logger);
        throw new NotImplementedException();
    }
}
