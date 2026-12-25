using MyBank.Primitives;

namespace MyBank.Core.Products.Domain;

/// <summary>
/// A day count (PE1 R14): the rule that says what part of a year a day is. It reads nothing and keeps nothing. No other code knows how many
/// days a year has.
/// </summary>
public interface IDayCount
{
    /// <summary>The word by which a product names it.</summary>
    DayCountWord Word { get; }

    /// <summary>The part of a year that the calendar date counts as. It answers for every date.</summary>
    YearPart On(BusinessDate date);
}
