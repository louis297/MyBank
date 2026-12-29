using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// Why a hold, an account freeze or a change of state is refused (CL5 R11, R14, R17, PE6 R8), with what was found. Every reason is one of the bank's business. A refusal writes nothing, so it uses
/// up no request id.
/// </summary>
public abstract record RestraintRefusal
{
    private RestraintRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry and on the wire.</summary>
    public string Word { get; }

    /// <summary>No account has the account number.</summary>
    public sealed record UnknownAccount(AccountNumber Account) : RestraintRefusal("unknownAccount");

    /// <summary>The money is in another currency than the account, whose currency is given.</summary>
    public sealed record WrongCurrency(AccountNumber Account, Currency Currency) : RestraintRefusal("wrongCurrency");

    /// <summary>The account is closed, for good, and takes nothing.</summary>
    public sealed record AccountClosed(AccountNumber Account) : RestraintRefusal("accountClosed");

    /// <summary>The account has this account freeze in place, and so takes no hold and is not closed.</summary>
    public sealed record AccountFrozen(AccountNumber Account, AccountFreezeId Freeze, FreezeBlocks Blocks) : RestraintRefusal("accountFrozen");

    /// <summary>The account is dormant, and takes no hold.</summary>
    public sealed record AccountDormant(AccountNumber Account) : RestraintRefusal("accountDormant");

    /// <summary>The account has this account freeze in place, and has one at most.</summary>
    public sealed record AlreadyFrozen(AccountFreezeId Freeze, FreezeBlocks Blocks) : RestraintRefusal("alreadyFrozen");

    /// <summary>The account is in the state that was asked for.</summary>
    public sealed record SameState(AccountState State) : RestraintRefusal("sameState");

    /// <summary>The account has so much on hold, and so is not closed.</summary>
    public sealed record HoldsInPlace(Money OnHold) : RestraintRefusal("holdsInPlace");

    /// <summary>The kept balance of the account is this, above zero or below it, and so the account is not closed.</summary>
    public sealed record BalanceNotZero(Money Balance) : RestraintRefusal("balanceNotZero");

    /// <summary>A back-dated posting was booked to the account on the business date, which is given, and so the account is not closed on it.</summary>
    public sealed record BackDatedToday(BusinessDate BusinessDate) : RestraintRefusal("backDatedToday");

    /// <summary>The money is more than the account has available, which is given.</summary>
    public sealed record InsufficientFunds(Money Available) : RestraintRefusal("insufficientFunds");

    /// <summary>The account is unused since a date that is after the business date, which is given (PE5 R5), and so is not made open. No use case leaves an account so.</summary>
    public sealed record UnusedSinceLaterDate(AccountNumber Account, BusinessDate UnusedSince) : RestraintRefusal("unusedSinceLaterDate");
}
