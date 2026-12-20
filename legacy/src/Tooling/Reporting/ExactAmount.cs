using System.Globalization;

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

    public ExactAmount Plus(ExactAmount other) => new(Value + Same(other).Value, Currency);

    public ExactAmount Minus(ExactAmount other) => new(Value - Same(other).Value, Currency);

    /// <summary>Whether the amount needs no more decimal places than its currency has.</summary>
    public bool Fits
    {
        get
        {
            var scaled = Value;
            for (var place = 0; place < Currency.DecimalPlaces; place++)
            {
                scaled *= 10;
            }

            return decimal.Truncate(scaled) == scaled;
        }
    }

    /// <summary>The amount's text. There is none for an amount that does not fit its currency.</summary>
    public string Text => Fits
        ? Value.ToString("F" + Currency.DecimalPlaces.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
        : throw new InvalidOperationException($"{Value.ToString(CultureInfo.InvariantCulture)} {Currency.Code} needs more decimal places than {Currency.Code} has.");

    /// <summary>Equal as decimals, whatever the scale of each: there is no tolerance (R16).</summary>
    public bool SameAs(ExactAmount other) => Value == Same(other).Value;

    private ExactAmount Same(ExactAmount other) => other.Currency == Currency
        ? other
        : throw new InvalidOperationException($"An amount in {Currency.Code} and one in {other.Currency.Code} are not added or compared.");
}
