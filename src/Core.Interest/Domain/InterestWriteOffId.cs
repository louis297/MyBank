using System.Globalization;

namespace MyBank.Core.Interest.Domain;

/// <summary>The id that the core gives an interest write-off (PE6 R19). It may have gaps. A later write-off has a higher one.</summary>
public sealed record InterestWriteOffId
{
    private InterestWriteOffId(long value) => Value = value;

    public long Value { get; }

    /// <summary>The id, a whole number from 1. Throws when the number is none.</summary>
    public static InterestWriteOffId Of(long value) =>
        value >= 1 ? new InterestWriteOffId(value) : throw new ArgumentOutOfRangeException(nameof(value), value, "An interest write-off id is 1 or above.");

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
