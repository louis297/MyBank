namespace MyBank.Core.Ledger.Domain;

/// <summary>What a GL account is (ADR 0008 point 2, CL3 R8). It never changes.</summary>
public enum GlAccountType
{
    Asset,
    Liability,
    Equity,
    Income,
    Expense,
}
