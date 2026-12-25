using System.Globalization;

namespace MyBank.Core.Interest.Domain;

/// <summary>The id that the core gives an interest payment (PE2 R22). It may have gaps. A later interest payment has a higher one.</summary>
public sealed record InterestPaymentId
{
    private InterestPaymentId(long value) => Value = value;

    public long Value { get; }

    /// <summary>The id, a whole number from 1. Throws when the number is none.</summary>
    public static InterestPaymentId Of(long value) =>
        value >= 1 ? new InterestPaymentId(value) : throw new ArgumentOutOfRangeException(nameof(value), value, "An interest payment id is 1 or above.");

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
