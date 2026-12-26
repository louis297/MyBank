using System.Globalization;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>The number of a tax data record (PE4 R12): from 1 for each customer, in the order in which its records were written, with no gap.</summary>
public sealed record TaxDataNumber
{
    private TaxDataNumber(int value) => Value = value;

    public int Value { get; }

    /// <summary>The number. Throws when it is below 1.</summary>
    public static TaxDataNumber Of(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        return new TaxDataNumber(value);
    }

    /// <summary>The number of the record that is written after the one with this number, or of the first when there is none.</summary>
    public static TaxDataNumber After(TaxDataNumber? last) => new((last?.Value ?? 0) + 1);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
