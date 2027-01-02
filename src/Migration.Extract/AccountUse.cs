namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R17: what the transactions of one account say of its use. The profile sets it against the date that the account shows, and the transform brings that date only
/// where the two are the same (MG2 R29).
/// </summary>
internal static class AccountUse
{
    /// <summary>The deposits and the withdrawals of an account. An interest posting that Fineract made anew is no business (LG6 R35).</summary>
    public static IEnumerable<ReadRecord> Business(IEnumerable<ReadRecord> transactions) =>
        transactions.Where(transaction => transaction.Text("transactionType") is LegacyCodes.Deposit or LegacyCodes.Withdrawal);

    /// <summary>The last use of an account: its latest deposit or withdrawal that stands, or its activation (LG6 R76).</summary>
    public static DateOnly? LastGiven(ReadRecord account, IEnumerable<ReadRecord> transactions) =>
        Business(transactions).Where(transaction => transaction.FlagOrNull("reversed") == false).Max(transaction => transaction.DateOrNull("date")) ?? account.DateOrNull("activatedOnDate");
}
