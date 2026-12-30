namespace MyBank.FineractStandIn;

/// <summary>What a savings transaction is, with the name and the id Fineract gives its type (LG6 R41, LG3).</summary>
public sealed record TransactionKind(int Id, string Name, string Value)
{
    public static readonly TransactionKind Deposit = new(1, "deposit", "Deposit");
    public static readonly TransactionKind Withdrawal = new(2, "withdrawal", "Withdrawal");
    public static readonly TransactionKind InterestPosting = new(3, "interestPosting", "Interest posting");
    public static readonly TransactionKind WithholdTax = new(18, "withholdTax", "Withhold Tax");
    public static readonly TransactionKind OnHold = new(20, "onHold", "On Hold");
    public static readonly TransactionKind Release = new(21, "release", "Release");

    /// <summary>The code Fineract writes: <c>savingsAccountTransactionType.deposit</c>.</summary>
    public string Code => "savingsAccountTransactionType." + Name;
}

/// <summary>
/// A transaction the stand-in holds. An undo marks it in place (LG6 R33). It has the external id it was sent with, or
/// none (LG6 R24, R69).
/// </summary>
public sealed record StandInTransaction(
    long Id, TransactionKind Kind, decimal Amount, DateOnly Date, DateOnly SubmittedOn, bool Reversed, bool HeldBack, string? ExternalId)
{
    /// <summary>For a hold that was released, the id of its release; <c>0</c> for a hold in place and for any other transaction.</summary>
    public long ReleaseId { get; init; }

    /// <summary>Whether Fineract gives it the entry type <c>CREDIT</c>: a deposit, an interest posting and a release.</summary>
    internal bool IsCredit => Kind == TransactionKind.Deposit || Kind == TransactionKind.InterestPosting || Kind == TransactionKind.Release;
}

/// <summary>
/// A journal entry the stand-in holds, on the control account of its account's product, or on the GL account that the
/// product names for the other side.
/// </summary>
public sealed record StandInEntry(long Id, long TransactionId, TransactionKind Kind, bool Debit, decimal Amount, DateOnly TransactionDate, DateOnly SubmittedOn)
{
    /// <summary>The GL account, or null when its product names none.</summary>
    public long? GlAccountId { get; init; }
}
