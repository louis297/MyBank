using System.Globalization;
using System.Reflection;

namespace MyBank.Primitives.Tests;

/// <summary>PE2 R2 and R3: an unrounded amount has eight decimal places, comes from a calculation or from money, and becomes money only by rounding.</summary>
public class UnroundedAmountTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly Currency Usd = Currency.FromCode("USD");
    private static readonly Currency Jpy = Currency.FromCode("JPY");
    private static readonly Currency Kwd = Currency.FromCode("KWD");

    private static UnroundedAmount Nz(string amount) => Of(amount, "NZD");

    private static UnroundedAmount Of(string amount, string code) =>
        UnroundedAmount.FromCalculation(decimal.Parse(amount, CultureInfo.InvariantCulture), Currency.FromCode(code));

    [TestCase("0.194071", "NZD", "0.19407100")]
    [TestCase("0.006849315", "NZD", "0.00684932")]
    [TestCase("0.006849314999", "NZD", "0.00684931")]
    [TestCase("-0.006849315", "NZD", "-0.00684932")]
    [TestCase("2.739726027", "JPY", "2.73972603")]
    [TestCase("999999999999999.99999999", "KWD", "999999999999999.99999999")]
    public void A_calculation_ends_with_eight_decimal_places(string result, string code, string text)
    {
        var amount = Of(result, code);

        Assert.That(amount.ToString(), Is.EqualTo(text));
        Assert.That(amount.Amount, Is.EqualTo(decimal.Parse(text, CultureInfo.InvariantCulture)));
        Assert.That(amount.Currency, Is.EqualTo(Currency.FromCode(code)));
    }

    [Test]
    public void Money_is_widened_exactly()
    {
        Assert.That(UnroundedAmount.FromMoney(Money.Of(10.50m, Nzd)).ToString(), Is.EqualTo("10.50000000"));
        Assert.That(UnroundedAmount.FromMoney(Money.Of(1_050m, Jpy)).ToString(), Is.EqualTo("1050.00000000"));
        Assert.That(UnroundedAmount.FromMoney(Money.Of(1.234m, Kwd)).ToString(), Is.EqualTo("1.23400000"));
        Assert.That(UnroundedAmount.FromMoney(Money.Of(10.50m, Nzd)), Is.EqualTo(Nz("10.5")));
    }

    [Test]
    public void Amounts_of_one_currency_add_subtract_negate_and_compare()
    {
        var day = Nz("0.194071");

        Assert.That(Enumerable.Repeat(day, 9).Aggregate(UnroundedAmount.Zero(Nzd), (sum, one) => sum + one).ToString(), Is.EqualTo("1.74663900"));
        Assert.That(day - day, Is.EqualTo(UnroundedAmount.Zero(Nzd)));
        Assert.That((day - day).GetHashCode(), Is.EqualTo(UnroundedAmount.Zero(Nzd).GetHashCode()));
        Assert.That(-day, Is.EqualTo(Nz("-0.194071")));
        Assert.That(day > UnroundedAmount.Zero(Nzd), Is.True);
        Assert.That(day < Nz("0.194072"), Is.True);
        Assert.That(day <= Nz("0.19407100"), Is.True);
        Assert.That(day >= Nz("0.19407100"), Is.True);
        Assert.That(day == Nz("0.19407100"), Is.True);
        Assert.That(day != Nz("0.19407101"), Is.True);
    }

    [Test]
    public void Across_two_currencies_arithmetic_and_comparison_throw()
    {
        var other = Of("1", "USD");

        Assert.That(() => Nz("1") + other, Throws.InvalidOperationException);
        Assert.That(() => Nz("1") - other, Throws.InvalidOperationException);
        Assert.That(() => Nz("1") < other, Throws.InvalidOperationException);
        Assert.That(() => Nz("1").CompareTo(other), Throws.InvalidOperationException);
        Assert.That(Nz("1").Equals(other), Is.False);
        Assert.That(UnroundedAmount.Zero(Nzd) == UnroundedAmount.Zero(Usd), Is.False);
    }

    [Test]
    public void More_than_fifteen_digits_before_the_point_make_none()
    {
        Assert.That(() => UnroundedAmount.FromCalculation(1_000_000_000_000_000m, Nzd), Throws.ArgumentException);
        Assert.That(() => UnroundedAmount.FromCalculation(-1_000_000_000_000_000m, Nzd), Throws.ArgumentException);
        Assert.That(() => UnroundedAmount.FromCalculation(999_999_999_999_999.999999995m, Nzd), Throws.ArgumentException, "it has 16 digits once it is rounded");
        Assert.That(() => Nz("999999999999999.99999999") + Nz("0.00000001"), Throws.ArgumentException);
        Assert.That(() => Nz("-999999999999999.99999999") - Nz("0.00000001"), Throws.ArgumentException);
    }

    [TestCase("0.194071", "0.19407100")]
    [TestCase("-0.005", "-0.00500000")]
    [TestCase("0", "0.00000000")]
    [TestCase("-0.000000001", "0.00000000")]
    [TestCase("1050", "1050.00000000")]
    public void The_text_has_eight_decimal_places_and_zero_has_no_sign(string amount, string text) => Assert.That(Nz(amount).ToString(), Is.EqualTo(text));

    [Test]
    [SetCulture("de-DE")]
    public void A_culture_with_a_decimal_comma_writes_the_same() => Assert.That(Nz("1050.194071").ToString(), Is.EqualTo("1050.19407100"));

    [TestCase("0.12500000", "NZD", "0.13")]
    [TestCase("-0.12500000", "NZD", "-0.13")]
    [TestCase("0.12499999", "NZD", "0.12")]
    [TestCase("5.29481100", "NZD", "5.29")]
    [TestCase("0.00500000", "NZD", "0.01")]
    [TestCase("0.00499999", "NZD", "0.00")]
    [TestCase("-0.00499999", "NZD", "0.00")]
    [TestCase("0.01500000", "NZD", "0.02")]
    [TestCase("0.50000000", "JPY", "1")]
    [TestCase("2.50000000", "JPY", "3")]
    [TestCase("0.49999999", "JPY", "0")]
    [TestCase("0.00050000", "KWD", "0.001")]
    public void Rounding_goes_to_the_nearest_minor_unit_and_a_half_away_from_zero(string amount, string code, string money)
    {
        var rounded = Of(amount, code).Round(RoundingMode.HalfAwayFromZero);

        Assert.That(rounded.ToString(), Is.EqualTo(money));
        Assert.That(rounded.Currency, Is.EqualTo(Currency.FromCode(code)));
    }

    [Test]
    public void The_rounding_difference_is_the_amount_less_the_money()
    {
        Assert.That(Nz("5.29481100").RoundingDifference(RoundingMode.HalfAwayFromZero).ToString(), Is.EqualTo("0.00481100"));
        Assert.That(Nz("0.01500000").RoundingDifference(RoundingMode.HalfAwayFromZero).ToString(), Is.EqualTo("-0.00500000"));
        Assert.That(Nz("5.29").RoundingDifference(RoundingMode.HalfAwayFromZero), Is.EqualTo(UnroundedAmount.Zero(Nzd)));
    }

    [Test]
    public void A_mode_that_is_not_named_rounds_nothing()
    {
        Assert.That(() => Nz("0.125").Round(default), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.That(() => Nz("0.125").RoundingDifference(default), Throws.InstanceOf<ArgumentOutOfRangeException>());
        Assert.That(Enum.GetValues<RoundingMode>(), Is.EqualTo(new[] { RoundingMode.HalfAwayFromZero }));
    }

    [Test]
    public void Only_rounding_gives_money_and_nothing_takes_or_gives_a_double()
    {
        var methods = typeof(UnroundedAmount).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
        var names = typeof(UnroundedAmount).GetMembers(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).Select(member => member.Name).ToList();
        var types = methods.SelectMany(method => method.GetParameters().Select(parameter => parameter.ParameterType).Append(method.ReturnType)).ToList();

        Assert.That(methods.Where(method => method.ReturnType == typeof(Money)).Select(method => method.Name), Is.EqualTo(new[] { nameof(UnroundedAmount.Round) }));
        Assert.That(types, Has.None.AnyOf(typeof(double), typeof(float)));
        Assert.That(names, Has.None.AnyOf("op_Multiply", "op_Division", "op_Modulus", "op_Implicit", "op_Explicit"));
        Assert.That(typeof(UnroundedAmount).GetConstructors(), Is.Empty);
    }
}
