using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>The day as at which what a taking on brings holds (MG3 R6): the day at whose close it was true.</summary>
public static class DayAsAt
{
    /// <summary>Whether the core may take on, on a business date, what holds as at a day: when the day is the one before the date, by the calendar.</summary>
    /// <param name="asAt">The day as at. It may lie before the first business date.</param>
    /// <param name="businessDate">The business date.</param>
    public static bool IsTheDayBefore(BusinessDate asAt, BusinessDate businessDate) => throw new NotImplementedException();
}
