using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MyBank.Primitives;

/// <summary>
/// An amount of one currency (ADR 0004 points 6 to 11 and 34, CH2 R2 and R3, CH4 R8). It has no more decimal places than its
/// currency, zeros at the end aside, and at most 15 digits before the point. It never rounds. It may be negative.
/// There is no conversion to or from decimal, no division, and no multiplication that gives money: money times a factor is an
/// <see cref="UnroundedAmount"/> (ADR 0004 point 20, PE2 R2).
/// </summary>
public sealed class Money : IEquatable<Money>, IComparable<Money>
{
    /// <summary>The smallest amount with 16 digits before the point.</summary>
    private const decimal Limit = 1_000_000_000_000_000m;

    private const int MaxDigitsBeforePoint = 15;

    /// <summary>The longest text that is read: a minus sign, 15 digits, a point and four decimal places. The contract description says the same.</summary>
    private const int MaxTextLength = 21;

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
    /// leading zero but a single one before the point, and optionally a point and one digit or more, in at most 21 characters
    /// (CH11 R11). An amount that is finer than its currency is refused, never rounded.
    /// </summary>
    public static bool TryRead(string? text, Currency currency, [NotNullWhen(true)] out Money? money)
    {
        ArgumentNullException.ThrowIfNull(currency);
        money = null;
        if (text is null || text.Length > MaxTextLength)
        {
            return false;
        }

        var digits = text.AsSpan(text.StartsWith('-') ? 1 : 0);
        var point = digits.IndexOf('.');
        var whole = point < 0 ? digits : digits[..point];
        var places = point < 0 ? [] : digits[(point + 1)..];
        if (!AreDigits(whole) || (whole.Length > 1 && whole[0] == '0') || whole.Length > MaxDigitsBeforePoint)
        {
            return false;
        }

        if (point >= 0 && !AreDigits(places))
        {
            return false;
        }

        // The zeros at the end say nothing: what is left has to fit the currency, and then fits a decimal.
        places = places.TrimEnd('0');
        if (places.Length > currency.DecimalPlaces)
        {
            return false;
        }

        var amount = decimal.Parse(
            places.IsEmpty ? whole.ToString() : $"{whole}.{places}", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        return TryOf(text.StartsWith('-') ? -amount : amount, currency, out money);
    }

    /// <summary>Zero of the currency.</summary>
    public static Money Zero(Currency currency) => new(0m, currency);

    public static Money operator +(Money left, Money right) => Of(left.Amount + SameCurrency(left, right).Amount, left.Currency);

    public static Money operator -(Money left, Money right) => Of(left.Amount - SameCurrency(left, right).Amount, left.Currency);

    public static Money operator -(Money money) => Of(-money.Amount, money.Currency);

    /// <summary>The money times a factor, as from a calculation: an amount that only rounding makes money again.</summary>
    public static UnroundedAmount operator *(Money money, decimal factor) => UnroundedAmount.FromCalculation(money.Amount * factor, money.Currency);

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

    /// <summary>Whether the text is one digit or more, of 0 to 9.</summary>
    private static bool AreDigits(ReadOnlySpan<char> text) => !text.IsEmpty && !text.ContainsAnyExceptInRange('0', '9');

    private static Money SameCurrency(Money left, Money right)
    {
        ArgumentNullException.ThrowIfNull(right);
        return left.Currency.Equals(right.Currency)
            ? right
            : throw new InvalidOperationException($"Money of {left.Currency.Code} and of {right.Currency.Code} cannot be taken together.");
    }
}
