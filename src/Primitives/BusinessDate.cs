using System.Diagnostics.CodeAnalysis;

namespace MyBank.Primitives;

/// <summary>
/// One calendar date of the bank's business (ADR 0003 point 14, CH2 R4). It is made from a year, a month and a day,
/// or from a <see cref="DateOnly"/>, never from a clock: nothing of it takes or reads a time.
/// </summary>
public readonly struct BusinessDate : IEquatable<BusinessDate>, IComparable<BusinessDate>
{
    private readonly DateOnly _date;

    private BusinessDate(DateOnly date) => _date = date;

    /// <summary>The date of the year, the month and the day. Throws when no such date exists.</summary>
    public static BusinessDate Of(int year, int month, int day) => throw new NotImplementedException();

    /// <summary>The date of the year, the month and the day, or false when no such date exists.</summary>
    public static bool TryOf(int year, int month, int day, [NotNullWhen(true)] out BusinessDate? date) => throw new NotImplementedException();

    /// <summary>The business date of a calendar date.</summary>
    public static BusinessDate FromDateOnly(DateOnly date) => throw new NotImplementedException();

    /// <summary>The calendar date.</summary>
    public DateOnly ToDateOnly() => throw new NotImplementedException();

    /// <summary>The date moved by a number of days, forward or back.</summary>
    public BusinessDate AddDays(int days) => throw new NotImplementedException();

    public int CompareTo(BusinessDate other) => throw new NotImplementedException();

    public bool Equals(BusinessDate other) => throw new NotImplementedException();

    public override bool Equals(object? obj) => obj is BusinessDate other && Equals(other);

    public override int GetHashCode() => _date.GetHashCode();

    /// <summary>The date as <c>yyyy-MM-dd</c>.</summary>
    public override string ToString() => throw new NotImplementedException();

    public static bool operator ==(BusinessDate left, BusinessDate right) => left.Equals(right);

    public static bool operator !=(BusinessDate left, BusinessDate right) => !left.Equals(right);

    public static bool operator <(BusinessDate left, BusinessDate right) => left.CompareTo(right) < 0;

    public static bool operator >(BusinessDate left, BusinessDate right) => left.CompareTo(right) > 0;

    public static bool operator <=(BusinessDate left, BusinessDate right) => left.CompareTo(right) <= 0;

    public static bool operator >=(BusinessDate left, BusinessDate right) => left.CompareTo(right) >= 0;
}
