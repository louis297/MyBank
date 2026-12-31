using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract;

/// <summary>
/// The tables of the mapping spec (MG2 R20 to R30), as code: one row for each of their rows, and none that they do not have. A
/// value with no row stops whoever asks, and is never guessed.
/// </summary>
internal static class Mapping
{
    /// <summary>MG2 R30: the GL accounts of the legacy bank, in the ordinal order of their codes.</summary>
    public static IReadOnlyList<GlRow> GlAccounts { get; } =
    [
        .. new (string Code, string Side)[]
        {
            ("1010", GlRow.Debit), ("1900", GlRow.Debit), ("2010", GlRow.Credit), ("2030", GlRow.Credit),
            ("2900", GlRow.Credit), ("4900", GlRow.Credit), ("5010", GlRow.Debit), ("5900", GlRow.Debit),
        }.SelectMany(row => MappingCurrency.All.Select(currency => new GlRow($"{row.Code}-{currency.Code}", currency, row.Side))),
    ];

    /// <summary>The GL account that the accounts of a currency stand under, in both banks.</summary>
    public static string DepositsOf(MappingCurrency currency) => $"2010-{currency.Code}";
}

/// <summary>
/// One row of the table of MG2 R30 for one currency: a <c>glCode</c>, its currency, and the side that raises it, on which a control
/// report gives its figure (LG5 R14).
/// </summary>
internal sealed record GlRow(string Code, MappingCurrency Currency, string Side)
{
    public const string Debit = "debit";

    public const string Credit = "credit";
}
