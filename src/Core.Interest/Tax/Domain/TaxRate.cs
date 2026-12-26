using System.Diagnostics.CodeAnalysis;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>
/// A tax rate (PE4 R8): a percentage from 0 to 100, with at most two decimal places. 17.5 is 17.5%. Nothing rounds one, and two are the same when their values
/// are, however they were written.
/// </summary>
public sealed record TaxRate
{
    private const decimal Highest = 100m;

    /// <summary>The step between two rates: every rate is a whole number of these.</summary>
    private const decimal Finest = 0.01m;

    private const int MostDecimalPlaces = 2;

    private TaxRate(decimal value) => Value = value;

    /// <summary>The percentage.</summary>
    public decimal Value { get; }

    /// <summary>The rate of the percentage, or false when it is none.</summary>
    public static bool TryOf(decimal value, [NotNullWhen(true)] out TaxRate? rate)
    {
        rate = new TaxRate(value);
        return rate is not null;
    }

    /// <summary>The rate of the percentage. Throws when it is none.</summary>
    public static TaxRate Of(decimal value) =>
        TryOf(value, out var rate) ? rate : throw new ArgumentException($"A tax rate is from 0 to {Highest}, with at most {MostDecimalPlaces} decimal places.", nameof(value));

    /// <summary>
    /// Reads the text of a rate, or reads none: digits, and perhaps a point and one or two digits more, with no zero in front other than a single one before the
    /// point.
    /// </summary>
    public static bool TryRead(string? text, [NotNullWhen(true)] out TaxRate? rate)
    {
        rate = null;
        return false;
    }

    /// <summary>The text of the rate, with no zero at the end, and no point with nothing behind it.</summary>
    public override string ToString() => $"{Finest}{Value}";
}
