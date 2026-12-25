using MyBank.Core.Products.Domain;
using MyBank.Core.Products.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R14: the word of a day count, actual/365, and the day counts that a core knows.</summary>
public sealed class DayCountTests
{
    [TestCase("actual365")]
    [TestCase("a")]
    [TestCase("abcdefghij0123456789")]
    public void Small_letters_and_digits_are_the_word_of_a_day_count(string text)
    {
        Assert.That(DayCountWord.TryOf(text, out var word), Is.True);
        Assert.That(word?.Value, Is.EqualTo(text));
        Assert.That(DayCountWord.Of(text), Is.EqualTo(word));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("abcdefghij01234567890")]
    [TestCase("Actual365")]
    [TestCase("actual/365")]
    [TestCase("actual 365")]
    public void Any_other_text_is_no_word_of_one(string? text)
    {
        Assert.That(DayCountWord.TryOf(text, out var word), Is.False);
        Assert.That(word, Is.Null);
        Assert.That(() => DayCountWord.Of(text!), Throws.ArgumentException);
    }

    [TestCase(-1, 365)]
    [TestCase(1, 0)]
    [TestCase(1, -365)]
    public void Days_below_zero_and_a_year_with_no_day_are_no_part_of_a_year(int days, int daysInYear) =>
        Assert.That(() => YearPart.Of(days, daysInYear), Throws.InstanceOf<ArgumentOutOfRangeException>());

    [TestCase(2027, 3, 1)]
    [TestCase(2028, 2, 28)]
    [TestCase(2028, 2, 29)]
    [TestCase(2028, 12, 31)]
    [TestCase(2027, 12, 31)]
    public void Under_actual_365_every_date_is_one_day_of_365(int year, int month, int day)
    {
        var part = new Actual365().On(BusinessDate.Of(year, month, day));

        Assert.That((part.Days, part.DaysInYear), Is.EqualTo((1, 365)));
        Assert.That(new Actual365().Word.Value, Is.EqualTo("actual365"));
    }

    [TestCase(2028, 366)]
    [TestCase(2027, 365)]
    public void Under_actual_365_a_year_counts_the_days_that_it_has(int year, int days)
    {
        var first = BusinessDate.Of(year, 1, 1);
        var dates = Enumerable.Range(0, days).Select(first.AddDays).ToList();

        Assert.That(dates[^1], Is.EqualTo(BusinessDate.Of(year, 12, 31)));
        Assert.That(dates.Sum(date => new Actual365().On(date).Days), Is.EqualTo(days));
    }

    [Test]
    public void A_core_knows_the_day_counts_that_it_is_composed_with()
    {
        var actual365 = new Actual365();
        var alone = new DayCounts(actual365);

        Assert.That(alone.Find(DayCountWord.Of("actual365")), Is.SameAs(actual365));
        Assert.That(alone.Find(DayCountWord.Of("actual360")), Is.Null);

        var test360 = new Test360();
        var both = new DayCounts(actual365, test360);
        Assert.That(both.Find(DayCountWord.Of("actual365")), Is.SameAs(actual365));
        Assert.That(both.Find(DayCountWord.Of("test360")), Is.SameAs(test360));
        Assert.That(both.Find(DayCountWord.Of("test360"))?.On(BusinessDate.Of(2027, 3, 30)), Is.EqualTo(YearPart.Of(1, 360)));
        Assert.That(both.Find(DayCountWord.Of("test360"))?.On(BusinessDate.Of(2027, 3, 31)), Is.EqualTo(YearPart.Of(0, 360)));
    }

    [Test]
    public void Two_day_counts_with_one_word_are_the_day_counts_of_no_core() => Assert.That(() => new DayCounts(new Actual365(), new Actual365()), Throws.ArgumentException);
}
