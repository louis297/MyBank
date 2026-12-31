using MyBank.Core.Accounts.Domain;

namespace MyBank.Core.Interest.Domain;

/// <summary>Why an account is not taken on (MG3 R24). Nothing of it is written.</summary>
public abstract record TakeAccountOnRefusal
{
    private TakeAccountOnRefusal(string word) => Word = word;

    /// <summary>The word for it, in a log entry.</summary>
    public string Word { get; }

    /// <summary>
    /// For one of the reasons of Core.Accounts. An opening accrued interest in another currency than the product's has the reason of a balance that is, and one that
    /// is not what the account was taken on with that of an account number that is used.
    /// </summary>
    public sealed record OfTheAccount(AccountTakingOnRefusal Reason) : TakeAccountOnRefusal((Reason ?? throw new ArgumentNullException(nameof(Reason))).Word);

    /// <summary>It brings an opening accrued interest above zero, and its product pays no interest or names no GL accounts of interest (R21).</summary>
    public sealed record InterestUnderAProductThatPaysNone() : TakeAccountOnRefusal("interestUnderAProductThatPaysNone");
}
