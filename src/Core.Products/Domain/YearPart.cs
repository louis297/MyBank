namespace MyBank.Core.Products.Domain;

/// <summary>
/// The part of a year that a calendar date counts as (PE1 R14), as two whole numbers. It is no quotient: a calculation multiplies before
/// it divides (ADR 0004 point 21).
/// </summary>
public sealed record YearPart
{
    private YearPart(int days, int daysInYear) => (Days, DaysInYear) = (days, daysInYear);

    /// <summary>The days that the date counts as: zero or more.</summary>
    public int Days { get; }

    /// <summary>The days of the year that they are a part of: above zero.</summary>
    public int DaysInYear { get; }

    /// <summary>The part. Throws when the days are below zero, or the year has none.</summary>
    public static YearPart Of(int days, int daysInYear)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(daysInYear);
        return new YearPart(days, daysInYear);
    }
}
