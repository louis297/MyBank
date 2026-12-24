using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Accounts.Domain;

/// <summary>
/// An account posting that is asked for (CL7 R11): money that goes to an account.
/// </summary>
public sealed record AccountPosting
{
    private AccountPosting(string word, AccountNumber? to, GlAccountNumber? otherSide, Money amount) =>
        (Word, To, OtherSide, Amount) = (word, to, otherSide, amount);

    /// <summary>The word for the use case, in a log entry.</summary>
    public string Word { get; }

    /// <summary>The account that the money goes to.</summary>
    public AccountNumber? To { get; }

    /// <summary>The GL account of the other line of a credit.</summary>
    public GlAccountNumber? OtherSide { get; }

    public Money Amount { get; }

    /// <summary>The accounts that it names.</summary>
    public IReadOnlyList<AccountNumber> Accounts => [To!];

    /// <summary>Money for an account, from the other side.</summary>
    public static AccountPosting Credit(AccountNumber account, Money amount, GlAccountNumber otherSide) => new("credit", account, otherSide, amount);

    /// <summary>The first reason of the bank's business to refuse it (R14), or null when there is none.</summary>
    public AccountPostingRefusal? ReasonToRefuse(IReadOnlyDictionary<AccountNumber, FoundAccount> found) => null;

    /// <summary>Its two lines (R12), with the line numbers that the accounts' lines take (R10).</summary>
    public IReadOnlyList<PostingLine> Lines(IReadOnlyDictionary<AccountNumber, FoundAccount> found) => [];
}
