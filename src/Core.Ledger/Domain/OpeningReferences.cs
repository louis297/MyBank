namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The posting references of a taking on (MG3 R8). An account is taken on once, and a GL account has one opening posting in a batch, so no two postings get one
/// reference. None of the forms is one that an operator's reference, a booking reference or a reference of interest can have.
/// </summary>
public static class OpeningReferences
{
    /// <summary>What every one of them begins with, and no other reference.</summary>
    public const string Prefix = "OPN-";

    /// <summary>The largest account id that a reference of interest has room for. An account with a larger one could be taken on, and never be paid.</summary>
    private const long LargestAccountId = 9_999_999_999_999_999;

    /// <summary>The reference of the opening posting of an account. Throws for an account id of more than 16 digits, of which no reference of interest is made either.</summary>
    public static PostingReference OfAnAccount(BatchNumber batch, AccountId account) => Of(batch, "A", HeldToItsLength(account));

    /// <summary>The reference of the opening posting of a GL account.</summary>
    public static PostingReference OfAGlAccount(BatchNumber batch, GlAccountNumber glAccount) => Of(batch, "G", glAccount);

    /// <summary>The reference of the posting of a page's opening accrued interest. Throws as that of an account does.</summary>
    /// <param name="batch">The batch number.</param>
    /// <param name="lowest">The lowest account id among the records that the transaction writes.</param>
    public static PostingReference OfAPageOfInterest(BatchNumber batch, AccountId lowest) => Of(batch, "I", HeldToItsLength(lowest));

    private static AccountId HeldToItsLength(AccountId account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return account.Value <= LargestAccountId
            ? account
            : throw new ArgumentException($"The account id {account} has more than 16 digits, and makes no posting reference.", nameof(account));
    }

    private static PostingReference Of(BatchNumber batch, string form, object what)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(what);
        return PostingReference.Of($"{Prefix}{batch}-{form}-{what}");
    }
}
