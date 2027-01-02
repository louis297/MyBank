namespace MyBank.Migration.Extract.Domain;

/// <summary>
/// MG9 R8: a currency that the mapping has rows for (MG2 R30 and R32), and what an amount of money is in one. Nothing else on the
/// legacy side knows a number of decimal places.
/// </summary>
internal sealed record MappingCurrency
{
    /// <summary>Each of them has two decimal places.</summary>
    public const int DecimalPlaces = 2;

    private const decimal MinorUnit = 0.01m;

    /// <summary>The first amount with 16 digits before the point, which no amount of the new core holds.</summary>
    private const decimal Limit = 1_000_000_000_000_000m;

    private MappingCurrency(string code) => Code = code;

    public string Code { get; }

    /// <summary>The two, in the ordinal order of their codes.</summary>
    public static IReadOnlyList<MappingCurrency> All { get; } = [new("NZD"), new("USD")];

    /// <summary>
    /// Whether an amount is one that the new core holds as money: in whole minor units, the zeros at its end aside, and with at most 15 digits before the point. No
    /// amount is rounded or cut to be so.
    /// </summary>
    public static bool IsMoney(decimal amount) => amount % MinorUnit == 0 && IsHeld(amount);

    /// <summary>Whether an amount has at most 15 digits before the point.</summary>
    public static bool IsHeld(decimal amount) => amount is < Limit and > -Limit;

    /// <summary>The currency of a code, or null when the mapping has none.</summary>
    public static MappingCurrency? Find(string code) => All.FirstOrDefault(currency => currency.Code == code);
}
