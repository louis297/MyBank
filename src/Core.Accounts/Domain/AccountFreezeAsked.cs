using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Accounts.Domain;

/// <summary>An account freeze that is asked for (CL5 R14).</summary>
/// <param name="Account">The account that is to be frozen.</param>
/// <param name="Blocks">What the freeze is to block.</param>
/// <param name="Reason">Why, in the words of who asks.</param>
public sealed record AccountFreezeAsked(AccountNumber Account, FreezeBlocks Blocks, StatedReason Reason)
{
    /// <summary>The first reason to refuse it, or null when there is none.</summary>
    /// <param name="found">The account as it was found under its lock, or null when none has the number.</param>
    public RestraintRefusal? ReasonToRefuse(FoundAccount? found)
    {
        if (found is null)
        {
            return new RestraintRefusal.UnknownAccount(Account);
        }

        if (found.Balance.State == AccountState.Closed)
        {
            return new RestraintRefusal.AccountClosed(Account);
        }

        return found.Balance.Freeze is { } freeze ? new RestraintRefusal.AlreadyFrozen(freeze.Id, freeze.Blocks) : null;
    }
}

/// <summary>What makes two requests to place an account freeze the same (CL5 R14). Who asks is not part of it.</summary>
public sealed record AccountFreezeContent(AccountId Account, FreezeBlocks Blocks, StatedReason Reason);
