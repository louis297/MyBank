using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The trial balance (CL6 R4): the list of every GL account's balance, for each ledger currency. No figure of it adds two currencies.</summary>
public sealed record TrialBalance
{
    private TrialBalance(IReadOnlyList<CurrencyTrialBalance> currencies) => Currencies = currencies;

    /// <summary>One for each ledger currency, in the order of their codes. None in a core that keeps none.</summary>
    public IReadOnlyList<CurrencyTrialBalance> Currencies { get; }

    /// <summary>Whether every currency is balanced.</summary>
    public bool IsBalanced => Currencies.All(currency => currency.IsBalanced);

    /// <summary>The currencies that are not balanced, in the order of their codes.</summary>
    public IReadOnlyList<Currency> Unbalanced => [.. Currencies.Where(currency => !currency.IsBalanced).Select(currency => currency.Currency)];

    /// <summary>The trial balance of these currencies.</summary>
    public static TrialBalance Of(IEnumerable<CurrencyTrialBalance> currencies)
    {
        ArgumentNullException.ThrowIfNull(currencies);
        return new TrialBalance([.. currencies.OrderBy(currency => currency.Currency.Code, StringComparer.Ordinal)]);
    }
}
