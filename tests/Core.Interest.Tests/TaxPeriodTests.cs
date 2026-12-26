using System.Globalization;
using MyBank.Core.Interest.Tax.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE4 R21: the period of a tax report.</summary>
public sealed class TaxPeriodTests
{
    [TestCase("2026-12-01", "2026-12-01", "2026-12-01", "2026-12-31")]
    [TestCase("2026-12-31", "2026-12-15", "2026-12-01", "2026-12-31")]
    [TestCase("2026-12-01", "2027-01-01", "2026-12-01", "2027-01-31")]
    [TestCase("2027-04-01", "2028-03-01", "2027-04-01", "2028-03-31")]
    [TestCase("2027-02-01", "2028-01-01", "2027-02-01", "2028-01-31")]
    [TestCase("2028-02-01", "2028-02-01", "2028-02-01", "2028-02-29")]
    public void It_is_from_the_first_day_of_a_month_to_the_last_day_of_one(string inFirst, string inLast, string first, string last)
    {
        Assert.That(TaxPeriod.TryOf(Date(inFirst), Date(inLast), out var period), Is.True);
        Assert.That((period!.First, period.Last), Is.EqualTo((Date(first), Date(last))));
    }

    [TestCase("2027-01-01", "2026-12-31")]
    [TestCase("2026-12-01", "2027-12-01")]
    [TestCase("2026-12-01", "2036-12-01")]
    public void The_first_month_is_not_after_the_last_and_they_are_twelve_at_most(string inFirst, string inLast)
    {
        Assert.That(TaxPeriod.TryOf(Date(inFirst), Date(inLast), out var period), Is.False);
        Assert.That(period, Is.Null);
    }

    private static BusinessDate Date(string text) => BusinessDate.FromDateOnly(DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture));
}
