using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// Why a hold or an account freeze is refused (CL5 R11, R14), with what was found. Every reason is one of the bank's business. A refusal writes nothing, so it uses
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

    /// <summary>The account has this account freeze in place, and so takes no hold.</summary>
    public sealed record AccountFrozen(AccountNumber Account, AccountFreezeId Freeze, FreezeBlocks Blocks) : RestraintRefusal("accountFrozen");

    /// <summary>The account has this account freeze in place, and has one at most.</summary>
    public sealed record AlreadyFrozen(AccountFreezeId Freeze, FreezeBlocks Blocks) : RestraintRefusal("alreadyFrozen");

    /// <summary>The money is more than the account has available, which is given.</summary>
    public sealed record InsufficientFunds(Money Available) : RestraintRefusal("insufficientFunds");
}
