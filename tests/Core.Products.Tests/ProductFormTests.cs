using MyBank.Core.Products.Domain;

namespace MyBank.Core.Products.Tests;

/// <summary>PE1 R6 and R9: the forms of a product code, of the name of a product, and of an annual rate.</summary>
public sealed class ProductFormTests
{
    [TestCase("SNZD")]
    [TestCase("A")]
    [TestCase("SAVER-2027")]
    [TestCase("ABCDEFGHIJ0123456789")]
    public void Capital_letters_digits_and_hyphens_are_a_product_code(string text)
    {
        Assert.That(ProductCode.TryOf(text, out var code), Is.True);
        Assert.That(code?.Value, Is.EqualTo(text));
        Assert.That(ProductCode.Of(text), Is.EqualTo(code));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("ABCDEFGHIJ01234567890")]
    [TestCase("snzd")]
    [TestCase("S NZD")]
    [TestCase("SNZD ")]
    [TestCase("SNZĐ")]
    public void Any_other_text_is_no_product_code(string? text)
    {
        Assert.That(ProductCode.TryOf(text, out var code), Is.False);
        Assert.That(code, Is.Null);
        Assert.That(() => ProductCode.Of(text!), Throws.ArgumentException);
    }

    private static IEnumerable<TestCaseData> Names()
    {
        yield return new TestCaseData("Savings account (NZD)").SetName("A product's name with spaces");
        yield return new TestCaseData(new string('a', 70)).SetName("A product's name of 70 letters");
        yield return new TestCaseData(string.Concat(Enumerable.Repeat("😀", 70))).SetName("A product's name of 70 characters outside the basic plane");
    }

    [TestCaseSource(nameof(Names))]
    public void A_text_of_1_to_70_characters_is_the_name_of_a_product(string text)
    {
        Assert.That(ProductName.TryOf(text, out var name), Is.True);
        Assert.That(name?.Value, Is.EqualTo(text));
        Assert.That(ProductName.Of(text), Is.EqualTo(name));
    }

    private static IEnumerable<TestCaseData> NoNames()
    {
        yield return new TestCaseData(null).SetName("No name of a product: none");
        yield return new TestCaseData(string.Empty).SetName("No name of a product: the empty text");
        yield return new TestCaseData(new string('a', 71)).SetName("No name of a product: 71 letters");
        yield return new TestCaseData("Savings\naccount").SetName("No name of a product: a line feed");
        yield return new TestCaseData("Savings\ud83d").SetName("No name of a product: half a character");
    }

    [TestCaseSource(nameof(NoNames))]
    public void Any_other_text_is_no_name_of_a_product(string? text)
    {
        Assert.That(ProductName.TryOf(text, out var name), Is.False);
        Assert.That(name, Is.Null);
        Assert.That(() => ProductName.Of(text!), Throws.ArgumentException);
    }

    [TestCase("3.65", "3.65")]
    [TestCase("1.825", "1.825")]
    [TestCase("0", "0")]
    [TestCase("0.0001", "0.0001")]
    [TestCase("100", "100")]
    [TestCase("100.0000", "100")]
    [TestCase("3.6500", "3.65")]
    [TestCase("0.0", "0")]
    [TestCase("10", "10")]
    public void A_rate_is_read_and_is_written_with_no_zero_at_the_end(string text, string written)
    {
        Assert.That(AnnualRate.TryRead(text, out var rate), Is.True);
        Assert.That(rate?.ToString(), Is.EqualTo(written));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("-1")]
    [TestCase("+1")]
    [TestCase("100.0001")]
    [TestCase("101")]
    [TestCase("3.65000")]
    [TestCase("3.")]
    [TestCase(".5")]
    [TestCase("03.65")]
    [TestCase("00")]
    [TestCase("1e1")]
    [TestCase("3,65")]
    [TestCase("3.65 ")]
    [TestCase(" 3.65")]
    [TestCase("1 000")]
    [TestCase("3.6.5")]
    [TestCase("٣")]
    public void Any_other_text_is_no_rate(string? text)
    {
        Assert.That(AnnualRate.TryRead(text, out var rate), Is.False);
        Assert.That(rate, Is.Null);
    }

    [TestCase("3.65", "3.65")]
    [TestCase("1.825", "1.825")]
    [TestCase("0", "0")]
    [TestCase("100", "100")]
    [TestCase("3.6500", "3.65")]
    public void The_rate_of_a_number_is_written_as_its_text(string number, string written) =>
        Assert.That(AnnualRate.Of(Number(number)).ToString(), Is.EqualTo(written));

    [TestCase("-0.0001")]
    [TestCase("100.0001")]
    [TestCase("3.65001")]
    [TestCase("0.0000000000000000000000000001")]
    public void A_number_below_0_or_above_100_or_finer_than_four_places_is_no_rate(string number)
    {
        Assert.That(AnnualRate.TryOf(Number(number), out var rate), Is.False);
        Assert.That(rate, Is.Null);
        Assert.That(() => AnnualRate.Of(Number(number)), Throws.ArgumentException);
    }

    [Test]
    public void Two_rates_are_the_same_when_their_values_are()
    {
        AnnualRate.TryRead("3.65", out var one);
        AnnualRate.TryRead("3.6500", out var other);

        Assert.That(one, Is.Not.Null);
        Assert.That(one, Is.EqualTo(other));
        Assert.That(one!.GetHashCode(), Is.EqualTo(other!.GetHashCode()));
        Assert.That(one, Is.Not.EqualTo(AnnualRate.Of(3.66m)));
    }

    private static decimal Number(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
