using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What lifting an account freeze gave (CL5 R15).</summary>
public abstract record LiftAccountFreezeOutcome
{
    private LiftAccountFreezeOutcome()
    {
    }

    /// <summary>The account is not frozen from now on.</summary>
    public sealed record Lifted : LiftAccountFreezeOutcome;

    /// <summary>It was lifted before. Nothing changed: the lifting that is there keeps its reason and its name.</summary>
    public sealed record AlreadyLifted : LiftAccountFreezeOutcome;

    /// <summary>No account freeze has the id.</summary>
    public sealed record UnknownAccountFreeze : LiftAccountFreezeOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : LiftAccountFreezeOutcome;
}

/// <summary>
/// The use case that lifts an account freeze (CL5 R15). Nothing of the account refuses it. It is harmless to repeat by what it asks for:
/// that this account freeze is lifted.
/// </summary>
public sealed class AccountFreezeLifting(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<AccountFreezeLifting> logger)
{
    /// <summary>Lifts an account freeze.</summary>
    public Task<LiftAccountFreezeOutcome> Lift(AccountFreezeId freeze, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        _ = (transactions, taking, time, logger);
        throw new NotImplementedException();
    }
}
