namespace MyBank.Core.Eod.Domain;

/// <summary>
/// What a step counted for a business date (PE3 R10): a whole number, zero or above. It is of the date and not of the attempt that ended, and
/// what is counted is the step's own rule.
/// </summary>
public readonly record struct StepCount
{
    private StepCount(long value) => Value = value;

    public long Value { get; }

    /// <summary>The count. Throws when the number is below zero.</summary>
    public static StepCount Of(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        return new StepCount(value);
    }

    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
