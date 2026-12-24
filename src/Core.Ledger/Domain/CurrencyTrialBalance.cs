using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The trial balance of one ledger currency (CL6 R4): its GL accounts, with four totals.</summary>
public sealed record CurrencyTrialBalance
{
    private CurrencyTrialBalance(Currency currency, IReadOnlyList<TrialBalanceRow> rows) =>
        (Currency, Rows, Debits, Credits, DebitBalances, CreditBalances) = (currency, rows, Money.Zero(currency), Money.Zero(currency), Money.Zero(currency), Money.Zero(currency));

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
    public bool IsBalanced => throw new NotImplementedException();

    /// <summary>The trial balance of the currency over these rows. Throws when a row is in another currency.</summary>
    public static CurrencyTrialBalance Of(Currency currency, IEnumerable<TrialBalanceRow> rows)
    {
        ArgumentNullException.ThrowIfNull(currency);
        ArgumentNullException.ThrowIfNull(rows);
        return new CurrencyTrialBalance(currency, [.. rows]);
    }
}
