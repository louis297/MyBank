namespace MyBank.Legacy.Tooling;

/// <summary>A currency the legacy bank keeps accounts in, with its decimal places (LG2 R2).</summary>
public sealed record Currency(string Code, int DecimalPlaces);

/// <summary>
/// LG2 R2: the tooling's own table of currencies, with the figures of ADR 0004 point 3. It shares no code with the
/// bank's <c>Primitives</c>.
/// </summary>
public static class CurrencyTable
{
    public static IReadOnlyList<Currency> All { get; } = [new("NZD", 2), new("USD", 2)];

    /// <summary>The currency of that code, or null when the code is not in the table.</summary>
    public static Currency? Find(string code) => All.SingleOrDefault(currency => currency.Code == code);
}
