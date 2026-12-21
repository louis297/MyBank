namespace MyBank.Primitives.Tests;

/// <summary>CH2 R3: an amount is written in one form, in the invariant culture.</summary>
public class MoneyTextTests
{
    [TestCase("10.50", "NZD", "10.50")]
    [TestCase("10.5", "NZD", "10.50")]
    [TestCase("-0.01", "NZD", "-0.01")]
    [TestCase("0", "NZD", "0.00")]
    [TestCase("-0.00", "NZD", "0.00")]
    [TestCase("1050", "JPY", "1050")]
    [TestCase("0", "KWD", "0.000")]
    [TestCase("1234567.89", "NZD", "1234567.89")]
    public void An_amount_is_written_in_the_one_form(string amount, string code, string text)
    {
        var money = Money.Of(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Currency.FromCode(code));

        Assert.That(money.ToString(), Is.EqualTo(text));
    }

    [Test]
    public void For_a_log_entry_the_code_follows_the_amount()
    {
        Assert.That(Money.Of(10.5m, Currency.FromCode("NZD")).ToLogText(), Is.EqualTo("10.50 NZD"));
    }

    [Test]
    [SetCulture("de-DE")]
    public void A_culture_with_a_decimal_comma_writes_the_same()
    {
        var money = Money.Of(1234567.89m, Currency.FromCode("NZD"));

        Assert.That(money.ToString(), Is.EqualTo("1234567.89"));
        Assert.That(money.ToLogText(), Is.EqualTo("1234567.89 NZD"));
    }
}
