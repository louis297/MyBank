using System.Diagnostics.CodeAnalysis;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tax.Domain;

/// <summary>
/// The period of a tax report (PE4 R21): one calendar month, or up to twelve, one after the other, from the first day of the first to the last day of the last. It
/// counts business dates.
/// </summary>
public sealed record TaxPeriod
{
    /// <summary>The months that a period has at most: a year.</summary>
    public const int LongestInMonths = 12;

    private TaxPeriod(BusinessDate first, BusinessDate last) => (First, Last) = (first, last);

    public BusinessDate First { get; }

    public BusinessDate Last { get; }

    /// <summary>The period, or false when the first month is after the last or the run of months is too long.</summary>
    /// <param name="inFirstMonth">Any date of the first month.</param>
    /// <param name="inLastMonth">Any date of the last month.</param>
    /// <param name="period">The period.</param>
    public static bool TryOf(BusinessDate inFirstMonth, BusinessDate inLastMonth, [NotNullWhen(true)] out TaxPeriod? period)
    {
        var (first, last) = (inFirstMonth.ToDateOnly(), inLastMonth.ToDateOnly());
        var months = ((last.Year - first.Year) * 12) + last.Month - first.Month + 1;
        period = months is >= 1 and <= LongestInMonths
            ? new TaxPeriod(BusinessDate.Of(first.Year, first.Month, 1), BusinessDate.Of(last.Year, last.Month, DateTime.DaysInMonth(last.Year, last.Month)))
            : null;
        return period is not null;
    }
}
