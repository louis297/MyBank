namespace MyBank.Core.Ledger.Domain;

/// <summary>Whether a posting line is a debit or a credit (ADR 0008 point 6). The side is written beside the amount, never as a sign.</summary>
public enum Side
{
    Debit,
    Credit,
}
