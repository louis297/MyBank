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
}
