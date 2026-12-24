using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What placing an account freeze gave (CL5 R14).</summary>
public abstract record PlaceAccountFreezeOutcome
{
    private PlaceAccountFreezeOutcome()
    {
    }

    /// <summary>The account is frozen from now on.</summary>
    public sealed record Placed(AccountFreezeId Id) : PlaceAccountFreezeOutcome;

    /// <summary>The request id placed this account freeze, with the same content. Nothing changed, whatever has become of the freeze since.</summary>
    public sealed record AlreadyPlaced(AccountFreezeId Id) : PlaceAccountFreezeOutcome;

    /// <summary>The request id placed an account freeze with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : PlaceAccountFreezeOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(RestraintRefusal Reason) : PlaceAccountFreezeOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : PlaceAccountFreezeOutcome;
}

/// <summary>
/// The use case that freezes an account (CL5 R14): it blocks debits, or all activity, for as long as the account freeze is in place. It
/// moves no money and changes no hold. It is harmless to repeat by its request id, on any later day and whatever the state of the business date.
/// </summary>
public sealed class AccountFreezePlacing(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<AccountFreezePlacing> logger)
{
    /// <summary>Places an account freeze.</summary>
    public Task<PlaceAccountFreezeOutcome> Place(
        RequestId request, AccountNumber account, FreezeBlocks blocks, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        _ = (transactions, taking, time, logger);
        throw new NotImplementedException();
    }
}
