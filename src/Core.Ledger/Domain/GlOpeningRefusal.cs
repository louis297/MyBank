using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// Why the opening posting of a GL account is refused before the posting engine is asked (MG3 R9), with what was found. A refusal writes nothing, and uses no
/// posting reference up.
/// </summary>
public abstract record GlOpeningRefusal
{
    private GlOpeningRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry.</summary>
    public string Word { get; }

    /// <summary>The day as at is not the day before the business date, which is given (R6).</summary>
    public sealed record NotTheDayBefore(BusinessDate BusinessDate) : GlOpeningRefusal("notTheDayBefore");

    /// <summary>The chart has no GL account with the number.</summary>
    public sealed record UnknownGlAccount(GlAccountNumber GlAccount) : GlOpeningRefusal("unknownGlAccount");

    /// <summary>The GL account that brings the balance is the one that was named as the migration transit account.</summary>
    public sealed record SameGlAccount() : GlOpeningRefusal("sameGlAccount");

    /// <summary>Accounts stand under the GL account: its balance comes by the opening postings of its accounts.</summary>
    public sealed record HasSubledger(GlAccountNumber GlAccount) : GlOpeningRefusal("hasSubledger");

    /// <summary>The GL account is not in the currency of the money. Its own is given.</summary>
    public sealed record WrongCurrency(GlAccountNumber GlAccount, Currency Currency) : GlOpeningRefusal("wrongCurrency");
}
