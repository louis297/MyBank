using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// Why an account posting is refused by the bank's business (CL7 R14, CL4 R9, CL5 R7), with what was found. A refusal writes nothing, so it uses up no
/// posting reference and no line number. The reasons of bookkeeping are the ledger's.
/// </summary>
public abstract record AccountPostingRefusal
{
    private AccountPostingRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry and on the wire.</summary>
    public string Word { get; }

    /// <summary>No account has the account number.</summary>
    public sealed record UnknownAccount(AccountNumber Account) : AccountPostingRefusal("unknownAccount");

    /// <summary>The money is in another currency than the account, whose currency is given.</summary>
    public sealed record WrongCurrency(AccountNumber Account, Currency Currency) : AccountPostingRefusal("wrongCurrency");

    /// <summary>The two accounts of a transfer are one.</summary>
    public sealed record SameAccount() : AccountPostingRefusal("sameAccount");

    /// <summary>The value date is before the opening date of the account, which is given.</summary>
    public sealed record ValueDateBeforeOpening(AccountNumber Account, BusinessDate OpenedOn) : AccountPostingRefusal("valueDateBeforeOpening");

    /// <summary>The account has an account freeze in place, which is given, that stands in the way of the money.</summary>
    public sealed record AccountFrozen(AccountNumber Account, AccountFreezeId Freeze, FreezeBlocks Blocks) : AccountPostingRefusal("accountFrozen");

    /// <summary>The money is more than the account that it leaves has available, which is given.</summary>
    public sealed record InsufficientFunds(Money Available) : AccountPostingRefusal("insufficientFunds");
}
