using System.Globalization;

namespace MyBank.Core.Products.Domain;

/// <summary>The number of a rate set (PE1 R10): from 1 for each product, in the order in which its rate sets were written, with no gap.</summary>
public sealed record RateSetNumber
{
    /// <summary>The rate set that the opening of a product writes.</summary>
    public static readonly RateSetNumber First = new(1);

    private RateSetNumber(int value) => Value = value;

    public int Value { get; }

    /// <summary>The number. Throws when it is below 1.</summary>
    public static RateSetNumber Of(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        return new RateSetNumber(value);
    }

    /// <summary>The number of the rate set that is written after this one.</summary>
    public RateSetNumber Next() => new(Value + 1);

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
