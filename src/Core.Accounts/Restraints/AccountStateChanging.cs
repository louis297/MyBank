using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Restraints;

/// <summary>What changing the state of an account gave (CL5 R17).</summary>
public abstract record ChangeAccountStateOutcome
{
    private ChangeAccountStateOutcome()
    {
    }

    /// <summary>The account left one state, and is in the other from now on.</summary>
    public sealed record Changed(AccountState From, AccountState To) : ChangeAccountStateOutcome;

    /// <summary>The request id made this change, with the same content. Nothing changed, whatever the account has become since.</summary>
    public sealed record AlreadyChanged(AccountState From, AccountState To) : ChangeAccountStateOutcome;

    /// <summary>The request id made a change with other content. Nothing changed.</summary>
    public sealed record RequestIdReused : ChangeAccountStateOutcome;

    /// <summary>It is refused for a reason of the bank's business. Nothing was written.</summary>
    public sealed record Refused(RestraintRefusal Reason) : ChangeAccountStateOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : ChangeAccountStateOutcome;
}

/// <summary>
/// The use case that changes the state of an account (CL5 R17): it makes an account dormant, makes it open again, or closes it, for good.
/// Only an account that holds nothing, has nothing on hold and is not frozen is closed. It is harmless to repeat by its request id, on any
/// later day and whatever the state of the business date.
/// </summary>
public sealed class AccountStateChanging(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<AccountStateChanging> logger)
{
    /// <summary>Changes the state of an account.</summary>
    public Task<ChangeAccountStateOutcome> Change(
        RequestId request, AccountNumber account, AccountState state, StatedReason reason, AskedBy askedBy, CancellationToken cancellationToken)
    {
        _ = (transactions, taking, time, logger);
        throw new NotImplementedException();
    }
}
