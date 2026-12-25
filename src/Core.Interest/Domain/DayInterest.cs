using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Domain;

/// <summary>
/// A day's interest (PE2 R15, ADR 0009 points 6 and 7). It knows no day count and no number of days in a year: it is given the part of a year that the
/// date counts as.
/// </summary>
public static class DayInterest
{
    /// <summary>
    /// The interest of the balance for one date, zero or above. Each part of the balance earns the rate of its tier. The products and their sum are exact,
    /// and the one division is the last operation before the one rounding, which is that of an unrounded amount.
    /// </summary>
    /// <param name="balance">The balance. Zero, or one below zero, earns nothing.</param>
    /// <param name="tiers">The tiers of the rate set that holds on the date, in the currency of the balance.</param>
    /// <param name="part">The part of a year that the date counts as.</param>
    public static UnroundedAmount Of(Money balance, Tiers tiers, YearPart part)
    {
        ArgumentNullException.ThrowIfNull(tiers);
        ArgumentNullException.ThrowIfNull(part);
        var sum = tiers.PartsOf(balance).Sum(its => its.Part.Amount * its.Rate.Value);
        return UnroundedAmount.FromCalculation(sum * part.Days / (100m * part.DaysInYear), balance.Currency);
    }

    /// <summary>
    /// What the interest of one date changes by when the balance of the date is another than it was (PE6 R10): the day's interest of the one, less that of the
    /// other. Each is rounded by itself, as an accrual is, so an accrual and every later change of its day add up to the day's interest by the last balance. It is
    /// not the day's interest of the difference. It may be below zero.
    /// </summary>
    /// <param name="before">The balance as it was.</param>
    /// <param name="after">The balance as it is.</param>
    /// <param name="tiers">The tiers of the rate set that held on the date, in the currency of both balances.</param>
    /// <param name="part">The part of a year that the date counts as.</param>
    public static UnroundedAmount Change(Money before, Money after, Tiers tiers, YearPart part) => Of(after, tiers, part) - Of(before, tiers, part);
}
