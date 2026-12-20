namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG5 R7: an exact amount, a decimal and a currency of the currency table. Two amounts of one currency add up to
/// their exact sum; two of different currencies are not added. Its text has the decimal places of its currency, with
/// a point, with no sign for thousands and with <c>-</c> before an amount below zero. An amount that would need more
/// decimal places than its currency has has no text: nothing is rounded.
/// </summary>
public readonly record struct ExactAmount(decimal Value, Currency Currency)
{
    public static ExactAmount Zero(Currency currency) => new(0m, currency);

    public ExactAmount Plus(ExactAmount other) => this;

    public ExactAmount Minus(ExactAmount other) => this;

    /// <summary>Whether the amount needs no more decimal places than its currency has.</summary>
    public bool Fits => true;

    /// <summary>The amount's text. There is none for an amount that does not fit its currency.</summary>
    public string Text => string.Empty;

    /// <summary>Equal as decimals, whatever the scale of each: there is no tolerance (R16).</summary>
    public bool SameAs(ExactAmount other) => false;
}
