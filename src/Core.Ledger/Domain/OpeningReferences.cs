namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// The posting references of a taking on (MG3 R8). An account is taken on once, and a GL account has one opening posting in a batch, so no two postings get one
/// reference. None of the forms is one that an operator's reference, a booking reference or a reference of interest can have.
/// </summary>
public static class OpeningReferences
{
    /// <summary>What every one of them begins with, and no other reference.</summary>
    public const string Prefix = "OPN-";

    /// <summary>The reference of the opening posting of an account. Throws for an account id of more than 16 digits, which no reference has room for.</summary>
    public static PostingReference OfAnAccount(BatchNumber batch, AccountId account) => throw new NotImplementedException();

    /// <summary>The reference of the opening posting of a GL account.</summary>
    public static PostingReference OfAGlAccount(BatchNumber batch, GlAccountNumber glAccount) => throw new NotImplementedException();

    /// <summary>The reference of the posting of a page's opening accrued interest. Throws as that of an account does.</summary>
    /// <param name="batch">The batch number.</param>
    /// <param name="lowest">The lowest account id among the records that the transaction writes.</param>
    public static PostingReference OfAPageOfInterest(BatchNumber batch, AccountId lowest) => throw new NotImplementedException();
}
