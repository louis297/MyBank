namespace MyBank.Core.Ledger.Domain;

/// <summary>What there is to say of a side.</summary>
public static class Sides
{
    /// <summary>The other side: that of a line in the reversal of its posting (ADR 0008 point 21).</summary>
    public static Side Other(this Side side) => side switch
    {
        Side.Debit => Side.Credit,
        Side.Credit => Side.Debit,
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "No side of a posting line."),
    };
}
