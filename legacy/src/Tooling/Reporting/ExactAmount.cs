using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG5 R7: an exact amount, a decimal and a currency of the currency table. Two amounts of one currency add up to
/// their exact sum; two of different currencies are not added. Its text has the decimal places of its currency, with
/// a point, with no sign for thousands and with <c>-</c> before an amount below zero. An amount that needs more decimal
/// places than its currency has is written with them, as far as they are not zeros (MG6 R35): nothing is rounded.
/// </summary>
public readonly record struct ExactAmount(decimal Value, Currency Currency)
{
    public static ExactAmount Zero(Currency currency) => new(0m, currency);

    public ExactAmount Plus(ExactAmount other) => new(Value + Same(other).Value, Currency);

    public ExactAmount Minus(ExactAmount other) => new(Value - Same(other).Value, Currency);

    /// <summary>The amount's text.</summary>
    public string Text
    {
        get
        {
            var text = Value.ToString("F" + Math.Max((int)Value.Scale, Currency.DecimalPlaces).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            var kept = text.Length;
            for (var beyond = Value.Scale - Currency.DecimalPlaces; beyond > 0 && text[kept - 1] == '0'; beyond--)
            {
                kept--;
            }

            return text[..kept].TrimEnd('.');
        }
    }

    /// <summary>Equal as decimals, whatever the scale of each: there is no tolerance (R16).</summary>
    public bool SameAs(ExactAmount other) => Value == Same(other).Value;

    private ExactAmount Same(ExactAmount other) => other.Currency == Currency
        ? other
        : throw new InvalidOperationException($"An amount in {Currency.Code} and one in {other.Currency.Code} are not added or compared.");
}
