using System.Diagnostics.CodeAnalysis;

namespace MyBank.Primitives;

/// <summary>
/// An amount of one currency (ADR 0004 points 6 to 11 and 34, CH2 R2 and R3). It has no more decimal places than its
/// currency, zeros at the end aside, and at most 15 digits before the point. It never rounds. It may be negative.
/// There is no conversion to or from decimal, and no multiplication or division.
/// </summary>
public sealed class Money : IEquatable<Money>, IComparable<Money>
{
    private Money(decimal amount, Currency currency)
    {
        Amount = amount;
        Currency = currency;
    }

    /// <summary>The amount.</summary>
    public decimal Amount { get; }

    /// <summary>The currency.</summary>
    public Currency Currency { get; }

    /// <summary>The money of the amount and the currency. Throws when the amount is outside the form above.</summary>
    public static Money Of(decimal amount, Currency currency) => throw new NotImplementedException();

    /// <summary>The money of the amount and the currency, or false when the amount is outside the form above.</summary>
    public static bool TryOf(decimal amount, Currency currency, [NotNullWhen(true)] out Money? money) => throw new NotImplementedException();

    /// <summary>Zero of the currency.</summary>
    public static Money Zero(Currency currency) => throw new NotImplementedException();

    public static Money operator +(Money left, Money right) => throw new NotImplementedException();

    public static Money operator -(Money left, Money right) => throw new NotImplementedException();

    public static Money operator -(Money money) => throw new NotImplementedException();

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    public static bool operator ==(Money? left, Money? right) => Equals(left, right);

    public static bool operator !=(Money? left, Money? right) => !Equals(left, right);

    /// <summary>Compares with money of the same currency. Throws across two currencies.</summary>
    public int CompareTo(Money? other) => throw new NotImplementedException();

    public bool Equals(Money? other) => throw new NotImplementedException();

    public override bool Equals(object? obj) => Equals(obj as Money);

    public override int GetHashCode() => throw new NotImplementedException();

    /// <summary>The amount in the one form of ADR 0004 point 34: <c>10.50</c>, <c>-0.01</c>, <c>1050</c> for JPY.</summary>
    public override string ToString() => throw new NotImplementedException();

    /// <summary>The amount, a space and the code, for a log entry: <c>10.50 NZD</c>.</summary>
    public string ToLogText() => throw new NotImplementedException();
}
