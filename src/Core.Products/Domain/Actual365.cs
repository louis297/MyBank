using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>actual/365 (PE1 R14): every calendar date is one day of 365, 29 February included, so a year of 366 days pays a day more.</summary>
public sealed class Actual365 : IDayCount
{
    private static readonly YearPart OneDay = YearPart.Of(1, 365);

    public DayCountWord Word { get; } = DayCountWord.Of("actual365");

    public YearPart On(BusinessDate date) => OneDay;
}
