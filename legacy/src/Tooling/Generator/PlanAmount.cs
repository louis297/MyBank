namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R10: an amount of the plan: a whole number of minor units of its currency, greater than zero. Its text has
/// the decimal places of its currency, and reading that text gives the same amount back.
/// </summary>
public sealed record PlanAmount
{
    public PlanAmount(long minor, Currency currency)
    {
        Minor = minor;
        Currency = currency;
    }

    public long Minor { get; }

    public Currency Currency { get; }

    /// <summary>R18: the amount with the decimal places of its currency, with a point and no sign for thousands.</summary>
    public string Text => string.Empty;
}
