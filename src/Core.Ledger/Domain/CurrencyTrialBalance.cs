using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The trial balance of one ledger currency (CL6 R4): its GL accounts, with four totals.</summary>
public sealed record CurrencyTrialBalance
{
    private CurrencyTrialBalance(Currency currency, IReadOnlyList<TrialBalanceRow> rows)
    {
        (Currency, Rows) = (currency, rows);
        Debits = Sum(rows, row => row.Debits);
        Credits = Sum(rows, row => row.Credits);
        DebitBalances = Sum(rows.Where(row => row.BalanceSide == Side.Debit), row => row.Balance);
        CreditBalances = Sum(rows.Where(row => row.BalanceSide == Side.Credit), row => row.Balance);
    }

    public Currency Currency { get; }

    /// <summary>One for each GL account of the currency, in the order of their numbers.</summary>
    public IReadOnlyList<TrialBalanceRow> Rows { get; }

    /// <summary>The total debits: the sum of the debit lines of every GL account.</summary>
    public Money Debits { get; }

    /// <summary>The total credits.</summary>
    public Money Credits { get; }

    /// <summary>The sum of the balances that stand on the debit side, each with its own sign.</summary>
    public Money DebitBalances { get; }

    /// <summary>The sum of the balances that stand on the credit side.</summary>
    public Money CreditBalances { get; }

    /// <summary>Whether the total debits equal the total credits. The balances of the two sides are equal exactly then.</summary>
    public bool IsBalanced => Debits == Credits;

    /// <summary>The trial balance of the currency over these rows. Throws when a row is in another currency.</summary>
    public static CurrencyTrialBalance Of(Currency currency, IEnumerable<TrialBalanceRow> rows)
    {
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(rows);
        var ordered = rows.OrderBy(row => row.Number.Value, StringComparer.Ordinal).ToList();
        return ordered.Find(row => row.Content.Currency != currency) is { } another
            ? throw new ArgumentException($"The GL account {another.Number} is in {another.Content.Currency}, and the trial balance in {currency}.", nameof(rows))
            : new CurrencyTrialBalance(currency, ordered);
    }

    private Money Sum(IEnumerable<TrialBalanceRow> rows, Func<TrialBalanceRow, Money> figure) =>
        rows.Aggregate(Money.Zero(Currency), (sum, row) => sum + figure(row));
}
