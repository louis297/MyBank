namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG6 R7: an IRD number that passes, the tooling's own (ADR 0001 point 48).
/// </summary>
public sealed record TaxNumber
{
    /// <summary>R7: the bases a number is made from.</summary>
    public const int LeastBase = 1_000_000;

    public const int MostBase = 19_999_999;

    private TaxNumber(string text) => Text = text;

    /// <summary>The digits, with no zero before them: eight or nine.</summary>
    public string Text { get; }

    public static TaxNumber? Make(int @base) => null;
}
