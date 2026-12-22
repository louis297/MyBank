using System.Globalization;
using MyBank.Backends.Fineract.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract.Tests;

/// <summary>CH9 R10: a number is read from its text, exactly, and a date from an array of three whole numbers.</summary>
public sealed class WireTests
{
    private static readonly (string Text, decimal Number)[] Numbers =
    [
        ("250000.000000", 250000m), ("0", 0m), ("4.0", 4m), ("-5.00", -5m), ("0.000001", 0.000001m), ("999999999999999.999999", 999999999999999.999999m),
    ];

    [Test]
    public void A_number_is_read_from_its_text()
    {
        foreach (var (text, number) in Numbers)
        {
            Assert.That(Number(text), Is.EqualTo(number), text);
        }
    }

    [TestCase("1E+2")]
    [TestCase("1e2")]
    [TestCase("\"12.34\"")]
    [TestCase("null")]
    [TestCase("true")]
    [TestCase("[1]")]
    [TestCase("0.12345678901234567890123456789012", Description = "A decimal would round it.")]
    [TestCase("100000000000000000000000000000000", Description = "A decimal does not hold it.")]
    public void Another_form_of_a_number_is_not_read(string text)
    {
        Assert.That(Number("1"), Is.EqualTo(1m));
        Assert.That(Number(text), Is.Null);
    }

    [Test]
    public void A_date_is_read_from_three_whole_numbers() =>
        Assert.That(Date("[2026,12,1]"), Is.EqualTo(BusinessDate.Of(2026, 12, 1)));

    [TestCase("[2026,2,30]")]
    [TestCase("[2026,12]")]
    [TestCase("[2026,12,1,0]")]
    [TestCase("\"2026-12-01\"")]
    [TestCase("[2026,12,1.5]")]
    [TestCase("[2026,12,\"1\"]")]
    [TestCase("null")]
    public void Another_form_of_a_date_is_not_read(string text)
    {
        Assert.That(Date("[2026,12,1]"), Is.Not.Null);
        Assert.That(Date(text), Is.Null);
    }

    [Test]
    [SetCulture("de-DE")]
    public void Under_a_culture_with_a_decimal_comma_the_same_texts_are_read_the_same()
    {
        Assert.That(CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator, Is.EqualTo(","));
        A_number_is_read_from_its_text();
        A_date_is_read_from_three_whole_numbers();
    }

    private static decimal? Number(string json) => Wire.TryNumber(Canned.Element(json), out var number) ? number : null;

    private static BusinessDate? Date(string json) => Wire.TryDate(Canned.Element(json), out var date) ? date : null;
}
