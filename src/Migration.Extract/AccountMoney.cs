namespace MyBank.Migration.Extract;

/// <summary>
/// MG2 R16: what the transactions of one account say of its money. The profile sets two files of one extract against each other by
/// these sums, and the transform takes a balance from them where the two differ (CR7). None of them is a control total (MG4 R29).
/// </summary>
internal static class AccountMoney
{
    private const string Credit = "CREDIT";
    private const string Debit = "DEBIT";

    /// <summary>
    /// What an account's transactions give: every credit that moves money less every debit that does. One with another entry
    /// type, or none, counts as nothing here, and the profile's values of <c>entryType</c> show that there is one.
    /// </summary>
    public static decimal Given(IEnumerable<ReadRecord> transactions) =>
        transactions.Where(MovesMoney).Sum(transaction => transaction.TextOrNull("entryType") switch
        {
            Credit => Amount(transaction),
            Debit => -Amount(transaction),
            _ => 0,
        });

    /// <summary>The sum of the holds of an account that were neither released nor reversed.</summary>
    public static decimal OnHold(IEnumerable<ReadRecord> transactions) => HoldsInPlace(transactions).Sum(Amount);

    /// <summary>The holds of an account that were neither released nor reversed, in the order in which they are given.</summary>
    public static IEnumerable<ReadRecord> HoldsInPlace(IEnumerable<ReadRecord> transactions) => transactions.Where(IsHoldInPlace);

    /// <summary>Whether a transaction moves money and is neither a credit nor a debit.</summary>
    public static bool MovesMoneyNeitherWay(ReadRecord transaction) => MovesMoney(transaction) && transaction.TextOrNull("entryType") is not (Credit or Debit);

    /// <summary>A hold and a release move no money, and nor does what was reversed.</summary>
    private static bool MovesMoney(ReadRecord transaction) =>
        transaction.FlagOrNull("reversed") == false && transaction.Text("transactionType") is not (LegacyCodes.Hold or LegacyCodes.Release);

    private static bool IsHoldInPlace(ReadRecord transaction) =>
        transaction.Text("transactionType") == LegacyCodes.Hold && transaction.FlagOrNull("released") == false && transaction.FlagOrNull("reversed") == false;

    private static decimal Amount(ReadRecord transaction) => transaction.AmountOrNull("amount")!.Value;
}
