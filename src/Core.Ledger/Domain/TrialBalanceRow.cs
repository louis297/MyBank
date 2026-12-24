using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>A GL account in the trial balance (CL6 R4).</summary>
/// <param name="Number">Its number.</param>
/// <param name="Content">Its name, its type, its currency, and whether accounts stand under it.</param>
/// <param name="Debits">The sum of its debit lines, in its currency.</param>
/// <param name="Credits">The sum of its credit lines.</param>
public sealed record TrialBalanceRow(GlAccountNumber Number, GlAccountContent Content, Money Debits, Money Credits)
{
    /// <summary>Its balance (CL3 R22), which may be below zero.</summary>
    public Money Balance => Bookkeeping.Balance(Content.Type, Debits, Credits);

    /// <summary>The side on which its balance stands: the one that raises it, also when the balance is below zero.</summary>
    public Side BalanceSide => Content.Type.RaisedBy();
}
