namespace MyBank.Core.Ledger.Domain;

/// <summary>What the type of a GL account decides (ADR 0008 points 2 and 4, CL3 R8).</summary>
public static class GlAccountTypes
{
    /// <summary>The side that raises the balance: a debit for an asset and an expense, a credit for the other three.</summary>
    public static Side RaisedBy(this GlAccountType type) => type switch
    {
        GlAccountType.Asset or GlAccountType.Expense => Side.Debit,
        GlAccountType.Liability or GlAccountType.Equity or GlAccountType.Income => Side.Credit,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No type of a GL account."),
    };

    /// <summary>Whether accounts may stand under it. An account is money that the bank owes, so only under a liability.</summary>
    public static bool MayHaveSubledger(this GlAccountType type) => type == GlAccountType.Liability;
}
