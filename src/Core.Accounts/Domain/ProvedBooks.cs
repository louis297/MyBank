namespace MyBank.Core.Accounts.Domain;

/// <summary>What a proof run says of the books (CL6 R9).</summary>
public enum ProvedBooks
{
    /// <summary>Every currency is balanced, every GL account of the comparison agrees, and no account differs.</summary>
    Agree,

    /// <summary>One of these does not hold.</summary>
    Differ,
}
