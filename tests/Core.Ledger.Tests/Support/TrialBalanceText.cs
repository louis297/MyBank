using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;

namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>A trial balance as lines of text, so that a test sets every figure and every row of it at once.</summary>
public static class TrialBalanceText
{
    /// <summary>For each currency its four totals, and then its GL accounts.</summary>
    public static IReadOnlyList<string> Text(TrialBalance balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        return [.. balance.Currencies.SelectMany(Text)];
    }

    public static IReadOnlyList<string> Text(CurrencyTrialBalance balance)
    {
        ArgumentNullException.ThrowIfNull(balance);
        return
        [
            $"{balance.Currency.Code}: {balance.Debits} {Sign(balance.Debits == balance.Credits)} {balance.Credits}, " +
            $"{balance.DebitBalances} {Sign(balance.DebitBalances == balance.CreditBalances)} {balance.CreditBalances}",
            .. balance.Rows.Select(row => $"{row.Number}: {row.Debits} - {row.Credits} = {row.Balance} {StoreWords.Of(row.BalanceSide)}"),
        ];
    }

    private static string Sign(bool equal) => equal ? "=" : "≠";
}
