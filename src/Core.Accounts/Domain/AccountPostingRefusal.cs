using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// Why an account posting is refused by the bank's business (CL7 R14, CL4 R9, CL5 R7), or a reversal is (CL5 R8, PE2 R12), with what was found. A refusal writes nothing, so it uses up no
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

    /// <summary>The posting to reverse is no movement but one of the bank's own, whose kind is given (PE2 R12).</summary>
    public sealed record NotAMovement(PostingKind Kind) : AccountPostingRefusal("notAMovement");

    /// <summary>The account is closed, and takes nothing.</summary>
    public sealed record AccountClosed(AccountNumber Account) : AccountPostingRefusal("accountClosed");

    /// <summary>The account has an account freeze in place, which is given, that stands in the way of the money.</summary>
    public sealed record AccountFrozen(AccountNumber Account, AccountFreezeId Freeze, FreezeBlocks Blocks) : AccountPostingRefusal("accountFrozen");

    /// <summary>The account is dormant, and no money leaves it.</summary>
    public sealed record AccountDormant(AccountNumber Account) : AccountPostingRefusal("accountDormant");

    /// <summary>The money is more than the account that it leaves has available, which is given.</summary>
    public sealed record InsufficientFunds(Money Available) : AccountPostingRefusal("insufficientFunds");

    /// <summary>The account is unused since a date that is after the business date, which is given (PE5 R5). No use case leaves an account so.</summary>
    public sealed record UnusedSinceLaterDate(AccountNumber Account, BusinessDate UnusedSince) : AccountPostingRefusal("unusedSinceLaterDate");
}
