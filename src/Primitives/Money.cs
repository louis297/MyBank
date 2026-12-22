using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Primitives;

/// <summary>
/// An amount of one currency (ADR 0004 points 6 to 11 and 34, CH2 R2 and R3). It has no more decimal places than its
/// currency, zeros at the end aside, and at most 15 digits before the point. It never rounds. It may be negative.
/// There is no conversion to or from decimal, and no multiplication or division.
/// </summary>
public sealed class Money : IEquatable<Money>, IComparable<Money>
{
    /// <summary>The smallest amount with 16 digits before the point.</summary>
    private const decimal Limit = 1_000_000_000_000_000m;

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
    public static Money Of(decimal amount, Currency currency) =>
        TryOf(amount, currency, out var money)
            ? money
            : throw new ArgumentException(
                $"The amount does not fit {currency.Code}: at most {currency.DecimalPlaces} decimal places and 15 digits before the point.",
                nameof(amount));

    /// <summary>The money of the amount and the currency, or false when the amount is outside the form above.</summary>
    public static bool TryOf(decimal amount, Currency currency, [NotNullWhen(true)] out Money? money)
    {
        ArgumentNullException.ThrowIfNull(currency);
        money = null;
        if (amount >= Limit || amount <= -Limit || decimal.Round(amount, currency.DecimalPlaces) != amount)
        {
            return false;
        }

        // Zero is one value, never with a sign (ADR 0004 point 34).
        money = new Money(amount == 0m ? 0m : amount, currency);
        return true;
    }

    /// <summary>
    /// Reads the text of an amount of the currency (CH4 R8), or reads none: an optional minus sign, digits with no
    /// leading zero but a single one before the point, and optionally a point and one digit or more. An amount that is
    /// finer than its currency is refused, never rounded.
    /// </summary>
    public static bool TryRead(string? text, Currency currency, [NotNullWhen(true)] out Money? money) => throw new NotImplementedException();

    /// <summary>Zero of the currency.</summary>
    public static Money Zero(Currency currency) => new(0m, currency);

    public static Money operator +(Money left, Money right) => Of(left.Amount + SameCurrency(left, right).Amount, left.Currency);

    public static Money operator -(Money left, Money right) => Of(left.Amount - SameCurrency(left, right).Amount, left.Currency);

    public static Money operator -(Money money) => Of(-money.Amount, money.Currency);

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    public static bool operator ==(Money? left, Money? right) => Equals(left, right);

    public static bool operator !=(Money? left, Money? right) => !Equals(left, right);

    /// <summary>Compares with money of the same currency. Throws across two currencies.</summary>
    public int CompareTo(Money? other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Amount.CompareTo(SameCurrency(this, other).Amount);
    }

    public bool Equals(Money? other) => other is not null && Currency.Equals(other.Currency) && Amount == other.Amount;

    public override bool Equals(object? obj) => Equals(obj as Money);

    public override int GetHashCode() => HashCode.Combine(Currency, Amount);

    /// <summary>The amount in the one form of ADR 0004 point 34: <c>10.50</c>, <c>-0.01</c>, <c>1050</c> for JPY.</summary>
    public override string ToString() =>
        Amount.ToString("F" + Currency.DecimalPlaces.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    /// <summary>The amount, a space and the code, for a log entry: <c>10.50 NZD</c>.</summary>
    public string ToLogText() => $"{this} {Currency.Code}";

    private static Money SameCurrency(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(right);
        return left.Currency.Equals(right.Currency)
            ? right
            : throw new InvalidOperationException($"Money of {left.Currency.Code} and of {right.Currency.Code} cannot be taken together.");
    }
}
