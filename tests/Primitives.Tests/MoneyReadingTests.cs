namespace MyBank.Primitives.Tests;

/// <summary>CH4 R8: the text of an amount is read in one form, in the invariant culture, and never rounded.</summary>
public class MoneyReadingTests
{
    private static Money? Read(string? text, string code)
    {
        Money? money = null;
        var read = false;
        Assert.That(() => read = Money.TryRead(text, Currency.FromCode(code), out money), Throws.Nothing);
        Assert.That(read, Is.EqualTo(money is not null));
        return money;
    }

    private static Money Of(string amount, string code) =>
        Money.Of(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Currency.FromCode(code));

    [TestCase("10.50", "NZD", "10.50")]
    [TestCase("10.5", "NZD", "10.50")]
    [TestCase("10.5000", "NZD", "10.50")]
    [TestCase("10", "NZD", "10.00")]
    [TestCase("0.01", "NZD", "0.01")]
    [TestCase("1050", "JPY", "1050")]
    [TestCase("1050.00", "JPY", "1050")]
    [TestCase("1.234", "KWD", "1.234")]
    [TestCase("-0.01", "NZD", "-0.01")]
    [TestCase("0", "NZD", "0")]
    [TestCase("-0", "NZD", "0")]
    [TestCase("999999999999999.99", "NZD", "999999999999999.99")]
    public void An_amount_in_the_form_is_read(string text, string code, string amount)
    {
        Assert.That(Read(text, code), Is.EqualTo(Of(amount, code)));
    }

    // ---- CH11 R11: a text has at most 21 characters ----

    [TestCase("10.50000000000000000", "10.50")]
    [TestCase("10.500000000000000000", "10.50")]
    [TestCase("-999999999999999.0000", "-999999999999999")]
    public void A_text_of_21_characters_at_most_is_read_with_the_zeros_at_its_end(string text, string amount)
    {
        Assert.That(text, Has.Length.LessThanOrEqualTo(21));
        Assert.That(Read(text, "NZD"), Is.EqualTo(Of(amount, "NZD")));
    }

    [TestCase("10.5000000000000000000")]
    [TestCase("-999999999999999.00000")]
    [TestCase("1234567890123456789012")]
    [TestCase("0000000000000000000000")]
    [TestCase("10.50000000000000000a0")]
    public void A_text_of_22_characters_is_not_read(string text)
    {
        Assert.That(text, Has.Length.EqualTo(22));
        Assert.That(Read(text, "NZD"), Is.Null);
    }

    [Test]
    public void A_text_with_200_zeros_at_its_end_is_not_read()
    {
        Assert.That(Read("10.5" + new string('0', 200), "NZD"), Is.Null);
    }

    [TestCase("10.505", "NZD")]
    [TestCase("10.5", "JPY")]
    [TestCase("1.2345", "KWD")]
    [TestCase("1e2", "NZD")]
    [TestCase("+10.50", "NZD")]
    [TestCase("10,50", "NZD")]
    [TestCase("1,000.00", "NZD")]
    [TestCase(" 10.50", "NZD")]
    [TestCase("10.50 ", "NZD")]
    [TestCase("10.50\n", "NZD")]
    [TestCase("010.50", "NZD")]
    [TestCase("00", "NZD")]
    [TestCase(".50", "NZD")]
    [TestCase("10.", "NZD")]
    [TestCase("-", "NZD")]
    [TestCase("--1", "NZD")]
    [TestCase("1.0.0", "NZD")]
    [TestCase("\u0661\u0660", "NZD")]
    [TestCase("", "NZD")]
    [TestCase(null, "NZD")]
    [TestCase("1000000000000000.00", "NZD")]
    [TestCase("100000000000000000000000000000000000000000", "NZD")]
    public void Every_other_text_is_not_read(string? text, string code)
    {
        Assert.That(Read(text, code), Is.Null);
    }

    [Test]
    public void A_digit_below_what_a_decimal_holds_is_not_rounded_away()
    {
        Assert.That(Read("10.5" + new string('0', 60) + "1", "NZD"), Is.Null);
    }

    [TestCase("10.50", "NZD")]
    [TestCase("-1234567.89", "NZD")]
    [TestCase("0", "KWD")]
    [TestCase("1050", "JPY")]
    [TestCase("0.001", "KWD")]
    public void What_is_written_is_read_back_as_the_same_money(string amount, string code)
    {
        var money = Of(amount, code);

        Assert.That(Read(money.ToString(), code), Is.EqualTo(money));
    }

    [Test]
    [SetCulture("de-DE")]
    public void A_culture_with_a_decimal_comma_reads_the_same()
    {
        Assert.That(Read("1234.56", "NZD"), Is.EqualTo(Of("1234.56", "NZD")));
        Assert.That(Read("1234,56", "NZD"), Is.Null);
        Assert.That(Read("1.234,56", "NZD"), Is.Null);
    }
}
