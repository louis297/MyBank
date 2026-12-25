using MyBank.Core.Interest.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>
/// PE2 R15: a day's interest. The figures are those of the table "A day's interest, by hand". PE6 R10: what it changes by, with the figures of "A back-dated posting,
/// by hand".
/// </summary>
public sealed class DayInterestTests
{
    private static readonly YearPart OneDay = YearPart.Of(1, 365);

    [TestCase("NZD", "1000.00", "3.65", "0.10000000")]
    [TestCase("NZD", "1940.71", "3.65", "0.19407100")]
    [TestCase("NZD", "0.01", "3.65", "0.00000100")]
    [TestCase("NZD", "0.00", "3.65", "0.00000000")]
    [TestCase("NZD", "-5.00", "3.65", "0.00000000")]
    [TestCase("USD", "100.00", "1.825", "0.00500000")]
    [TestCase("NZD", "100.00", "5", "0.01369863")]
    [TestCase("NZD", "50.00", "5", "0.00684932")]
    [TestCase("JPY", "1000000", "0.1", "2.73972603")]
    [TestCase("KWD", "1234.567", "2.5", "0.08455938")]
    public void One_rate(string currency, string balance, string rate, string interest) =>
        Assert.That(DayInterest.Of(Read(balance, currency), Tiers.Of(From("0", rate, currency)), OneDay).ToString(), Is.EqualTo(interest));

    [TestCase("60000.00", "6.00000000")]
    [TestCase("10000.01", "0.50000100")]
    public void The_tiers_of_TNZD(string balance, string interest)
    {
        var tiers = Tiers.Of(From("0.00", "1.825"), From("10000.00", "3.65"), From("50000.00", "5.475"));

        Assert.That(DayInterest.Of(Read(balance), tiers, OneDay).ToString(), Is.EqualTo(interest));
    }

    [TestCase(2, "0.20277778")]
    [TestCase(1, "0.10138889")]
    [TestCase(0, "0.00000000")]
    public void The_part_of_a_year_is_what_it_is_given(int days, string interest) =>
        Assert.That(DayInterest.Of(Read("1000.00"), Tiers.Of(From("0.00", "3.65")), YearPart.Of(days, 360)).ToString(), Is.EqualTo(interest));

    /// <summary>By hand: 100 x (1 + 2 + ... + 9) + 50 x 10 = 5,000, and that divided by 36,500 is 0.1369863013...</summary>
    [Test]
    public void Ten_tiers_at_ten_rates()
    {
        var tiers = Tiers.Of(Enumerable.Range(0, 10).Select(at => From($"{at * 100}.00", $"{at + 1}")));

        Assert.That(tiers.PartsOf(Read("950.00")).Aggregate(Read("0.00"), (sum, its) => sum + its.Part), Is.EqualTo(Read("950.00")));
        Assert.That(DayInterest.Of(Read("950.00"), tiers, OneDay).ToString(), Is.EqualTo("0.13698630"));
    }

    /// <summary>By hand: 999,999,999,999,999.99 at 100 for 1 day of 365 is that divided by 365, 2,739,726,027,397.260246...</summary>
    [Test]
    public void The_largest_balance_at_the_highest_rate_is_worked_out() =>
        Assert.That(DayInterest.Of(Read("999999999999999.99"), Tiers.Of(From("0.00", "100")), OneDay).ToString(), Is.EqualTo("2739726027397.26024658"));

    [Test]
    public void Tiers_in_another_currency_than_the_balance_are_a_mistake_of_the_caller() =>
        Assert.That(() => DayInterest.Of(Read("1.00", "USD"), Tiers.Of(From("0.00", "3.65")), OneDay), Throws.ArgumentException);

    [TestCase("1132.16", "2132.16", "0.10000000")]
    [TestCase("2636.76", "3636.76", "0.10000000")]
    [TestCase("2330.92", "3330.92", "0.10000000")]
    [TestCase("2336.21", "3336.21", "0.10000000")]
    [TestCase("1000.00", "0.00", "-0.10000000")]
    [TestCase("1003.00", "3.00", "-0.10000000")]
    [TestCase("20.00", "-80.00", "-0.00200000")]
    [TestCase("-80.00", "-20.00", "0.00000000")]
    [TestCase("0.00", "0.00", "0.00000000")]
    [TestCase("1000.00", "1000.00", "0.00000000")]
    public void What_a_day_changes_by(string before, string after, string change) =>
        Assert.That(DayInterest.Change(Read(before), Read(after), Tiers.Of(From("0.00", "3.65")), OneDay).ToString(), Is.EqualTo(change));

    /// <summary>The day's interest of the difference is 0.05000000: it stands in the first tier when it is by itself.</summary>
    [Test]
    public void A_change_that_crosses_the_edge_of_a_tier()
    {
        var tiers = Tiers.Of(From("0.00", "1.825"), From("10000.00", "3.65"), From("50000.00", "5.475"));

        Assert.That(DayInterest.Change(Read("10500.00"), Read("9500.00"), tiers, OneDay).ToString(), Is.EqualTo("-0.07500000"));
        Assert.That(DayInterest.Of(Read("1000.00"), tiers, OneDay).ToString(), Is.EqualTo("0.05000000"));
    }

    /// <summary>By hand: 0.01369863 less 0.00684932. The day's interest of the difference, 50.00, is 0.00684932.</summary>
    [Test]
    public void Each_of_the_two_is_rounded_and_their_difference_is_not() =>
        Assert.That(DayInterest.Change(Read("50.00"), Read("100.00"), Tiers.Of(From("0.00", "5")), OneDay).ToString(), Is.EqualTo("0.00684931"));

    [TestCase(2, "0.20277778")]
    [TestCase(0, "0.00000000")]
    public void A_change_by_the_part_of_a_year_that_it_is_given(int days, string change) =>
        Assert.That(DayInterest.Change(Read("1000.00"), Read("2000.00"), Tiers.Of(From("0.00", "3.65")), YearPart.Of(days, 360)).ToString(), Is.EqualTo(change));

    [Test]
    public void Two_currencies_in_a_change_are_a_mistake_of_the_caller()
    {
        var tiers = Tiers.Of(From("0.00", "3.65"));

        Assert.That(() => DayInterest.Change(Read("1.00", "USD"), Read("2.00", "USD"), tiers, OneDay), Throws.ArgumentException);
        Assert.That(() => DayInterest.Change(Read("1.00"), Read("2.00", "USD"), tiers, OneDay), Throws.ArgumentException);
        Assert.That(() => DayInterest.Change(Read("1.00", "USD"), Read("2.00"), tiers, OneDay), Throws.ArgumentException);
    }

    private static Money Read(string text, string currency = "NZD") =>
        Money.TryRead(text, Currency.FromCode(currency), out var money) ? money : throw new ArgumentException($"{text} is no money.", nameof(text));

    private static Tier From(string amount, string rate, string currency = "NZD") =>
        Tier.Of(Read(amount, currency), AnnualRate.Of(decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)));
}
