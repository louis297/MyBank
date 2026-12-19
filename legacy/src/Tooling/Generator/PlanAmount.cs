using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3 R10: an amount of the plan: a whole number of minor units of its currency, greater than zero. Its text has
/// the decimal places of its currency, and reading that text gives the same amount back.
/// </summary>
public sealed record PlanAmount
{
    public PlanAmount(long minor, Currency currency)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minor, 1);
        Minor = minor;
        Currency = currency;
    }

    public long Minor { get; }

    public Currency Currency { get; }

    /// <summary>R18: the amount with the decimal places of its currency, with a point and no sign for thousands.</summary>
    public string Text
    {
        get
        {
            var places = Currency.DecimalPlaces;
            var unit = MinorUnits(Currency, 1);
            var whole = (Minor / unit).ToString(CultureInfo.InvariantCulture);
            return places == 0 ? whole : whole + "." + (Minor % unit).ToString("D" + places, CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// LG3 R26: the amount as a decimal with the decimal places of its currency, so that it is written as
    /// <c>250000.00</c> and not <c>250000</c>.
    /// </summary>
    public decimal ToDecimal() => new(
        unchecked((int)(uint)(Minor & 0xFFFF_FFFF)), (int)(Minor >> 32), 0, false, (byte)Currency.DecimalPlaces);

    /// <summary>A number of whole units of a currency, in its minor units.</summary>
    public static long MinorUnits(Currency currency, long whole)
    {
        var minor = whole;
        for (var place = 0; place < currency.DecimalPlaces; place++)
        {
            minor *= 10;
        }

        return minor;
    }
}
