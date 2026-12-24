using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>A hold that is asked for (CL5 R11): money that is to be set aside on an account.</summary>
public sealed record HoldAsked
{
    /// <summary>Throws when the money is not above zero.</summary>
    public HoldAsked(AccountNumber account, Money money, StatedReason reason)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(money);
        ArgumentNullException.ThrowIfNull(reason);
        (Account, Reason) = (account, reason);
        Money = money > Money.Zero(money.Currency) ? money : throw new ArgumentException("A hold is of money above zero.", nameof(money));
    }

    public AccountNumber Account { get; }

    public Money Money { get; }

    public StatedReason Reason { get; }

    /// <summary>The first reason to refuse it, or null when there is none.</summary>
    /// <param name="found">The account as it was found under its lock, or null when none has the number.</param>
    public RestraintRefusal? ReasonToRefuse(FoundAccount? found)
    {
        if (found is null)
        {
            return new RestraintRefusal.UnknownAccount(Account);
        }

        if (found.Account.Currency != Money.Currency)
        {
            return new RestraintRefusal.WrongCurrency(Account, found.Account.Currency);
        }

        if (found.Balance.State == AccountState.Closed)
        {
            return new RestraintRefusal.AccountClosed(Account);
        }

        if (found.Balance.Freeze is { } freeze)
        {
            return new RestraintRefusal.AccountFrozen(Account, freeze.Id, freeze.Blocks);
        }

        if (found.Balance.State == AccountState.Dormant)
        {
            return new RestraintRefusal.AccountDormant(Account);
        }

        return found.Balance.Covers(Money) ? null : new RestraintRefusal.InsufficientFunds(found.Balance.Available);
    }
}

/// <summary>What makes two requests to place a hold the same (CL5 R11). Who asks is not part of it.</summary>
public sealed record HoldContent(AccountId Account, Money Money, StatedReason Reason);
