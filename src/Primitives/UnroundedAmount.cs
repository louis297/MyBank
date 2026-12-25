using System.Globalization;

namespace MyBank.Primitives;

/// <summary>
/// The result of a calculation of an amount, in one currency (ADR 0004 points 19 to 22, PE2 R2): a day's interest, an account's accrued interest.
/// It has exactly eight decimal places, whatever the currency, and at most 15 digits before the point. It may be negative. It is never posted or
/// paid: only <see cref="Round"/> makes money of it. Nothing multiplies or divides one, and there is no conversion to or from decimal.
/// </summary>
public sealed class UnroundedAmount : IEquatable<UnroundedAmount>, IComparable<UnroundedAmount>
{
    /// <summary>The number of decimal places, whatever the currency.</summary>
    public const int DecimalPlaces = 8;

    /// <summary>The smallest amount with 16 digits before the point.</summary>
    private const decimal Limit = 1_000_000_000_000_000m;

    private UnroundedAmount(decimal amount, Currency currency)
    {
        Amount = amount;
        Currency = currency;
    }

    /// <summary>The amount.</summary>
    public decimal Amount { get; }

    /// <summary>The currency.</summary>
    public Currency Currency { get; }

    /// <summary>
    /// What a calculation of an amount ended with, rounded to eight decimal places, half away from zero. That is the last step of every
    /// calculation of an amount (ADR 0004 point 21), and it is made here and nowhere else. Throws when 15 digits before the point do not hold it.
    /// </summary>
    public static UnroundedAmount FromCalculation(decimal result, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        var amount = decimal.Round(result, DecimalPlaces, MidpointRounding.AwayFromZero);

        // Zero is one value, never with a sign (ADR 0004 point 34).
        return amount is < Limit and > -Limit
            ? new UnroundedAmount(amount == 0m ? 0m : amount, currency)
            : throw new ArgumentException($"The result does not fit an unrounded amount of {currency.Code}: at most 15 digits before the point.", nameof(result));
    }

    /// <summary>The money, exactly.</summary>
    public static UnroundedAmount FromMoney(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        return new UnroundedAmount(money.Amount, money.Currency);
    }

    /// <summary>Zero of the currency.</summary>
    public static UnroundedAmount Zero(Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return new UnroundedAmount(0m, currency);
    }

    public static UnroundedAmount operator +(UnroundedAmount left, UnroundedAmount right) =>
        FromCalculation(left.Amount + SameCurrency(left, right).Amount, left.Currency);

    public static UnroundedAmount operator -(UnroundedAmount left, UnroundedAmount right) =>
        FromCalculation(left.Amount - SameCurrency(left, right).Amount, left.Currency);

    public static UnroundedAmount operator -(UnroundedAmount amount) => FromCalculation(-amount.Amount, amount.Currency);

    public static bool operator <(UnroundedAmount left, UnroundedAmount right) => left.CompareTo(right) < 0;

    public static bool operator >(UnroundedAmount left, UnroundedAmount right) => left.CompareTo(right) > 0;

    public static bool operator <=(UnroundedAmount left, UnroundedAmount right) => left.CompareTo(right) <= 0;

    public static bool operator >=(UnroundedAmount left, UnroundedAmount right) => left.CompareTo(right) >= 0;

    public static bool operator ==(UnroundedAmount? left, UnroundedAmount? right) => Equals(left, right);

    public static bool operator !=(UnroundedAmount? left, UnroundedAmount? right) => !Equals(left, right);

    /// <summary>The money that this rounds to (PE2 R3): the nearest minor unit of the currency, by the mode that the caller names.</summary>
    public Money Round(RoundingMode mode) => mode switch
    {
        RoundingMode.HalfAwayFromZero => Money.Of(decimal.Round(Amount, Currency.DecimalPlaces, MidpointRounding.AwayFromZero), Currency),
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "An amount is rounded by a mode that its caller names."),
    };

    /// <summary>The rounding difference (PE2 R3): this less the money that it rounds to, at most half a minor unit either way.</summary>
    public UnroundedAmount RoundingDifference(RoundingMode mode) => this - FromMoney(Round(mode));

    /// <summary>Compares with an amount of the same currency. Throws across two currencies.</summary>
    public int CompareTo(UnroundedAmount? other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Amount.CompareTo(SameCurrency(this, other).Amount);
    }

    public bool Equals(UnroundedAmount? other) => other is not null && Currency.Equals(other.Currency) && Amount == other.Amount;

    public override bool Equals(object? obj) => Equals(obj as UnroundedAmount);

    public override int GetHashCode() => HashCode.Combine(Currency, Amount);

    /// <summary>The amount in its one form: an optional minus sign, digits, a point and eight digits, as in <c>0.19407100</c>.</summary>
    public override string ToString() => Amount.ToString("F8", CultureInfo.InvariantCulture);

    private static UnroundedAmount SameCurrency(UnroundedAmount left, UnroundedAmount right)
    {
        ArgumentNullException.ThrowIfNull(right);
        return left.Currency.Equals(right.Currency)
            ? right
            : throw new InvalidOperationException($"Unrounded amounts of {left.Currency.Code} and of {right.Currency.Code} cannot be taken together.");
    }
}
