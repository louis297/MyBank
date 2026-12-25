using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>Why a bank posting is refused by the bank's business (PE2 R11), with what was found. The reasons of bookkeeping are the ledger's.</summary>
public abstract record BankPostingRefusal
{
    private BankPostingRefusal()
    {
    }

    /// <summary>No account has the id.</summary>
    public sealed record UnknownAccount : BankPostingRefusal;

    /// <summary>The money is in another currency than the account, whose currency is given.</summary>
    public sealed record WrongCurrency(Currency Currency) : BankPostingRefusal;

    /// <summary>The account is closed, and takes nothing.</summary>
    public sealed record AccountClosed : BankPostingRefusal;
}
