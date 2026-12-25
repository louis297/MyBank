using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests.Support;

/// <summary>A day count of another form than actual/365 (PE1 R14), so that nothing is built on that one: the 31st of a month counts as no day of a year of 360.</summary>
internal sealed class Test360 : IDayCount
{
    public DayCountWord Word { get; } = DayCountWord.Of("test360");

    public YearPart On(BusinessDate date) => YearPart.Of(date.ToDateOnly().Day == 31 ? 0 : 1, 360);
}
