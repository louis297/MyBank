namespace MyBank.Migration.Extract;

/// <summary>Fineract's codes that the legacy side asks about, written whole as an extract has them (MG4 R22).</summary>
internal static class LegacyCodes
{
    public const string AccountStatusStart = "savingsAccountStatusType.";

    public const string Active = AccountStatusStart + "active";

    public const string Closed = AccountStatusStart + "closed";

    /// <summary>Applied for and never approved (LG6 R80).</summary>
    public const string Pending = AccountStatusStart + "submitted.and.pending.approval";

    public const string AccountSubStatusStart = "SavingsAccountSubStatusEnum.";

    public const string NotBlocked = AccountSubStatusStart + "none";

    public const string ActiveCustomer = "clientStatusType.active";

    public const string ActiveIdentifier = "clientIdentifierStatusType.active";

    public const string GlTypeStart = "accountType.";

    /// <summary>The one type of transaction whose <c>released</c> is not <c>null</c> (MG4 R19).</summary>
    public const string Hold = "savingsAccountTransactionType.onHold";

    public const string Deposit = "savingsAccountTransactionType.deposit";

    public const string Withdrawal = "savingsAccountTransactionType.withdrawal";

    public const string Release = "savingsAccountTransactionType.release";

    public const string InterestPosting = "savingsAccountTransactionType.interestPosting";

    public const string WithholdTax = "savingsAccountTransactionType.withholdTax";

    /// <summary>A code without the beginning that every code of its kind has, as a line for a person names it.</summary>
    public static string Without(string start, string code) => code.StartsWith(start, StringComparison.Ordinal) ? code[start.Length..] : code;
}
