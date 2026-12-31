using MyBank.Core.Accounts.Domain;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL2 R5 to R7: the forms of what a customer holds, and the customer number of a serial.</summary>
public sealed class CustomerFormTests
{
    [TestCase("C100001")]
    [TestCase("C000004")]
    [TestCase("C999999")]
    public void The_letter_C_and_six_digits_are_a_customer_number(string text)
    {
        Assert.That(CustomerNumber.TryOf(text, out var number), Is.True);
        Assert.That(number?.Value, Is.EqualTo(text));
        Assert.That(CustomerNumber.Of(text), Is.EqualTo(number));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("c100001")]
    [TestCase("C10001")]
    [TestCase("C1000001")]
    [TestCase("D100001")]
    [TestCase("C10000A")]
    [TestCase("C10000١")]
    [TestCase("C100001 ")]
    public void Any_other_text_is_no_customer_number(string? text)
    {
        Assert.That(CustomerNumber.TryOf(text, out var number), Is.False);
        Assert.That(number, Is.Null);
        Assert.That(() => CustomerNumber.Of(text!), Throws.ArgumentException);
    }

    [TestCase(1, "C100001")]
    [TestCase(2, "C100002")]
    [TestCase(899_999, "C999999")]
    [TestCase(900_000, null)]
    public void A_serial_gives_its_customer_number_until_the_last(int serial, string? number) => Assert.That(CustomerNumber.OfSerial(serial)?.Value, Is.EqualTo(number));

    /// <summary>MG3 R11: the core never issues a number up to C100000, and a customer is taken on only with one of those.</summary>
    [TestCase("C000001", false)]
    [TestCase("C100000", false)]
    [TestCase("C100001", true)]
    [TestCase("C999999", true)]
    public void A_customer_number_says_whether_it_is_in_the_range_of_the_core(string text, bool isInTheRange) =>
        Assert.That(() => CustomerNumber.Of(text).IsInTheRangeOfTheCore, Is.EqualTo(isInTheRange));

    [TestCase("person", CustomerKind.Person)]
    [TestCase("organisation", CustomerKind.Organisation)]
    public void A_kind_has_its_word(string word, CustomerKind kind)
    {
        Assert.That(CustomerKinds.TryOf(word, out var its), Is.True);
        Assert.That(its, Is.EqualTo(kind));
        Assert.That(kind.Word(), Is.EqualTo(word));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Person")]
    [TestCase("company")]
    public void Any_other_word_is_no_kind(string? word) => Assert.That(CustomerKinds.TryOf(word, out _), Is.False);

    private static IEnumerable<TestCaseData> Names()
    {
        yield return new TestCaseData("A").SetName("A customer's name of one letter");
        yield return new TestCaseData("Kauri Timber Limited").SetName("A customer's name with spaces");
        yield return new TestCaseData(new string('a', 140)).SetName("A customer's name of 140 letters");
        yield return new TestCaseData(string.Concat(Enumerable.Repeat("😀", 140))).SetName("A customer's name of 140 characters outside the basic plane");
    }

    [TestCaseSource(nameof(Names))]
    public void A_text_of_1_to_140_characters_is_a_name_and_is_kept_as_it_is(string text)
    {
        Assert.That(CustomerName.TryOf(text, out var name), Is.True);
        Assert.That(name?.Value, Is.EqualTo(text));
        Assert.That(CustomerName.Of(text), Is.EqualTo(name));
    }

    private static IEnumerable<TestCaseData> NoNames()
    {
        yield return new TestCaseData(null).SetName("No text, for a customer's name");
        yield return new TestCaseData(string.Empty).SetName("The empty text, for a customer's name");
        yield return new TestCaseData(new string('a', 141)).SetName("A text of 141 letters");
        yield return new TestCaseData(string.Concat(Enumerable.Repeat("😀", 141))).SetName("A text of 141 characters outside the basic plane");
        yield return new TestCaseData("Aroha\nNgata").SetName("A name with a line feed");
        yield return new TestCaseData("Aroha \ud83d").SetName("A name with half a character");
    }

    [TestCaseSource(nameof(NoNames))]
    public void Any_other_text_is_no_name(string? text)
    {
        Assert.That(CustomerName.TryOf(text, out var name), Is.False);
        Assert.That(name, Is.Null);
        Assert.That(() => CustomerName.Of(text!), Throws.ArgumentException);
    }

    [TestCase("2026-12-24-customer-1")]
    [TestCase("a")]
    [TestCase("abcdefghijklmnopqrstuvwxyzABCDEFGHI")]
    public void A_text_of_1_to_35_letters_digits_and_hyphens_is_a_request_id(string text)
    {
        Assert.That(RequestId.TryOf(text, out var id), Is.True);
        Assert.That(id?.Value, Is.EqualTo(text));
        Assert.That(RequestId.Of(text), Is.EqualTo(id));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("abcdefghijklmnopqrstuvwxyzABCDEFGHIJ")]
    [TestCase("a b")]
    [TestCase("a_b")]
    [TestCase("é")]
    public void Any_other_text_is_no_request_id(string? text)
    {
        Assert.That(RequestId.TryOf(text, out var id), Is.False);
        Assert.That(id, Is.Null);
        Assert.That(() => RequestId.Of(text!), Throws.ArgumentException);
    }

    [Test]
    public void Two_request_ids_that_differ_in_the_case_of_a_letter_are_two() => Assert.That(RequestId.Of("abc"), Is.Not.EqualTo(RequestId.Of("ABC")));
}
