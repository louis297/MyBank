using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Core.Products.Domain;

/// <summary>
/// An annual rate (PE1 R9): a percentage a year, from 0 to 100, with at most four decimal places. 3.65 is 3.65% a year. Nothing rounds
/// one, and two are the same when their values are, however they were written.
/// </summary>
public sealed record AnnualRate
{
    private const decimal Highest = 100m;

    /// <summary>The step between two rates: every rate is a whole number of these.</summary>
    private const decimal Finest = 0.0001m;

    private const int MostDecimalPlaces = 4;

    private AnnualRate(decimal value) => Value = value;

    /// <summary>The percentage.</summary>
    public decimal Value { get; }

    /// <summary>The rate of the percentage, or false when it is none.</summary>
    public static bool TryOf(decimal value, [NotNullWhen(true)] out AnnualRate? rate)
    {
        rate = value is >= 0m and <= Highest && value % Finest == 0m ? new AnnualRate(value) : null;
        return rate is not null;
    }

    /// <summary>The rate of the percentage. Throws when it is none.</summary>
    public static AnnualRate Of(decimal value) =>
        TryOf(value, out var rate) ? rate : throw new ArgumentException($"An annual rate is from 0 to 100, with at most {MostDecimalPlaces} decimal places.", nameof(value));

    /// <summary>
    /// Reads the text of a rate, or reads none: digits, and perhaps a point and one to four digits more, with no zero in front other than a
    /// single one before the point.
    /// </summary>
    public static bool TryRead(string? text, [NotNullWhen(true)] out AnnualRate? rate)
    {
        rate = null;
        return text is not null && HasTheForm(text)
            && decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            && TryOf(value, out rate);
    }

    /// <summary>The text of the rate, with no zero at the end, and no point with nothing behind it.</summary>
    public override string ToString() => Value.ToString("0.####", CultureInfo.InvariantCulture);

    private static bool HasTheForm(string text)
    {
        var point = text.IndexOf('.', StringComparison.Ordinal);
        var whole = point < 0 ? text : text[..point];
        return whole.Length > 0 && whole.All(char.IsAsciiDigit) && (whole == "0" || whole[0] != '0')
            && (point < 0 || (text[(point + 1)..] is { Length: >= 1 and <= MostDecimalPlaces } places && places.All(char.IsAsciiDigit)));
    }
}
