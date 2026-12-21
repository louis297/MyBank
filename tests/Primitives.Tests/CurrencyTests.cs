namespace MyBank.Primitives.Tests;

/// <summary>CH2 R1: a currency is made only from a code of the table, matched exactly.</summary>
public class CurrencyTests
{
    [TestCase("NZD", 2)]
    [TestCase("USD", 2)]
    [TestCase("JPY", 0)]
    [TestCase("KWD", 3)]
    public void A_code_of_the_table_makes_a_currency(string code, int decimalPlaces)
    {
        var currency = Currency.FromCode(code);

        Assert.That(currency.Code, Is.EqualTo(code));
        Assert.That(currency.DecimalPlaces, Is.EqualTo(decimalPlaces));
    }

    [TestCase("nzd")]
    [TestCase("NZD ")]
    [TestCase(" NZD")]
    [TestCase("XXX")]
    [TestCase("")]
    [TestCase(null)]
    public void Any_other_text_makes_none(string? code)
    {
        Assert.That(Currency.TryFromCode(code, out var currency), Is.False);
        Assert.That(currency, Is.Null);
        Assert.That(() => Currency.FromCode(code), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Two_currencies_of_one_code_are_equal()
    {
        var first = Currency.FromCode("NZD");
        var second = Currency.FromCode(string.Concat("NZ", "D"));

        Assert.That(first, Is.EqualTo(second));
        Assert.That(first == second, Is.True);
        Assert.That(first.GetHashCode(), Is.EqualTo(second.GetHashCode()));
    }

    [Test]
    public void Two_codes_are_two_currencies()
    {
        Assert.That(Currency.FromCode("NZD"), Is.Not.EqualTo(Currency.FromCode("USD")));
        Assert.That(Currency.FromCode("NZD") != Currency.FromCode("USD"), Is.True);
    }

    [Test]
    public void No_public_constructor_makes_a_currency_without_a_code()
    {
        Assert.That(typeof(Currency).GetConstructors(), Is.Empty);
        Assert.That(typeof(Currency).IsValueType, Is.False);
    }
}
