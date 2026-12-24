using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>A change of the state of an account that is asked for (CL5 R17).</summary>
/// <param name="Account">The account whose state is to change.</param>
/// <param name="State">The state that it is to go to.</param>
/// <param name="Reason">Why, in the words of who asks.</param>
public sealed record AccountStateChangeAsked(AccountNumber Account, AccountState State, StatedReason Reason)
{
    /// <summary>The first reason to refuse it, or null when there is none. Only closing needs anything of the account.</summary>
    /// <param name="found">The account as it was found under its lock, or null when none has the number.</param>
    public RestraintRefusal? ReasonToRefuse(FoundAccount? found)
    {
        if (found is null)
        {
            return new RestraintRefusal.UnknownAccount(Account);
        }

        var balance = found.Balance;
        if (balance.State == AccountState.Closed)
        {
            return new RestraintRefusal.AccountClosed(Account);
        }

        if (balance.State == State)
        {
            return new RestraintRefusal.SameState(State);
        }

        return State == AccountState.Closed ? ReasonNotToClose(balance) : null;
    }

    private RestraintRefusal? ReasonNotToClose(AccountBalance balance)
    {
        var nothing = Money.Zero(balance.Kept.Currency);
        if (balance.Freeze is { } freeze)
        {
            return new RestraintRefusal.AccountFrozen(Account, freeze.Id, freeze.Blocks);
        }

        if (balance.OnHold != nothing)
        {
            return new RestraintRefusal.HoldsInPlace(balance.OnHold);
        }

        return balance.Kept == nothing ? null : new RestraintRefusal.BalanceNotZero(balance.Kept);
    }
}

/// <summary>What makes two requests to change a state the same (CL5 R17). Who asks is not part of it.</summary>
public sealed record AccountStateChangeContent(AccountId Account, AccountState State, StatedReason Reason);
