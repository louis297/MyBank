using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>
/// A second day count (PE1 R14), so that nothing is built on actual/365: 2 days of 360 for the first day of a month, no day for the second, and 1 day of
/// 360 for every other date.
/// </summary>
internal sealed class DayCountOfTheTests : IDayCount
{
    public static readonly DayCountWord Called = DayCountWord.Of("ofthetests");

    public DayCountWord Word => Called;

    public YearPart On(BusinessDate date) => YearPart.Of(date.ToDateOnly().Day switch { 1 => 2, 2 => 0, _ => 1 }, 360);
}
