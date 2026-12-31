namespace MyBank.Core.Ledger.Domain;

/// <summary>
/// What a posting says it is (ADR 0008 point 10, CL3 R12). It is a closed list: a spec that books a new kind of thing adds a value.
/// No rule of bookkeeping reads it.
/// </summary>
public enum PostingKind
{
    /// <summary>An ordinary movement of money: whatever is neither interest nor tax.</summary>
    Movement,

    /// <summary>The accrued interest of a day, between interest expense and interest payable (PE2 R14). It names no account.</summary>
    Accrual,

    /// <summary>An interest payment into an account (PE2 R14).</summary>
    Interest,

    /// <summary>The tax that was withheld from an interest payment, from an account to a tax payable (PE4 R6).</summary>
    Tax,

    /// <summary>A balance that was kept elsewhere before and comes into the books, against a migration transit account (MG3 R4).</summary>
    Opening,
}
