using MyBank.Core.Interest.Domain;
using MyBank.Core.Products.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Interest.Tests;

/// <summary>PE2 R15: a day's interest. The figures are those of the table "A day's interest, by hand".</summary>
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

    private static Money Read(string text, string currency = "NZD") =>
        Money.TryRead(text, Currency.FromCode(currency), out var money) ? money : throw new ArgumentException($"{text} is no money.", nameof(text));

    private static Tier From(string amount, string rate, string currency = "NZD") =>
        Tier.Of(Read(amount, currency), AnnualRate.Of(decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)));
}
