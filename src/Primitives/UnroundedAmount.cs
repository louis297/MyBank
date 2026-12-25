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
    public static UnroundedAmount FromCalculation(decimal result, Currency currency) => throw new NotImplementedException();

    /// <summary>The money, exactly.</summary>
    public static UnroundedAmount FromMoney(Money money) => throw new NotImplementedException();

    /// <summary>Zero of the currency.</summary>
    public static UnroundedAmount Zero(Currency currency) => throw new NotImplementedException();

    public static UnroundedAmount operator +(UnroundedAmount left, UnroundedAmount right) => throw new NotImplementedException();

    public static UnroundedAmount operator -(UnroundedAmount left, UnroundedAmount right) => throw new NotImplementedException();

    public static UnroundedAmount operator -(UnroundedAmount amount) => throw new NotImplementedException();

    public static bool operator <(UnroundedAmount left, UnroundedAmount right) => left.CompareTo(right) < 0;

    public static bool operator >(UnroundedAmount left, UnroundedAmount right) => left.CompareTo(right) > 0;

    public static bool operator <=(UnroundedAmount left, UnroundedAmount right) => left.CompareTo(right) <= 0;

    public static bool operator >=(UnroundedAmount left, UnroundedAmount right) => left.CompareTo(right) >= 0;

    public static bool operator ==(UnroundedAmount? left, UnroundedAmount? right) => Equals(left, right);

    public static bool operator !=(UnroundedAmount? left, UnroundedAmount? right) => !Equals(left, right);

    /// <summary>The money that this rounds to (PE2 R3): the nearest minor unit of the currency, by the mode that the caller names.</summary>
    public Money Round(RoundingMode mode) => throw new NotImplementedException();

    /// <summary>The rounding difference (PE2 R3): this less the money that it rounds to, at most half a minor unit either way.</summary>
    public UnroundedAmount RoundingDifference(RoundingMode mode) => throw new NotImplementedException();

    /// <summary>Compares with an amount of the same currency. Throws across two currencies.</summary>
    public int CompareTo(UnroundedAmount? other) => throw new NotImplementedException();

    public bool Equals(UnroundedAmount? other) => other is not null && Currency.Equals(other.Currency) && Amount == other.Amount;

    public override bool Equals(object? obj) => Equals(obj as UnroundedAmount);

    public override int GetHashCode() => HashCode.Combine(Currency, Amount);

    /// <summary>The amount in its one form: an optional minus sign, digits, a point and eight digits, as in <c>0.19407100</c>.</summary>
    public override string ToString() => throw new NotImplementedException();
}
