using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R8: the forms of a GL account number and of a name, and what a type decides.</summary>
public sealed class GlAccountFormTests
{
    [TestCase("1010-NZD")]
    [TestCase("A")]
    [TestCase("ABCDEFGHIJ-123456789")]
    public void A_text_of_1_to_20_capital_letters_digits_and_hyphens_is_a_number(string text)
    {
        Assert.That(GlAccountNumber.TryOf(text, out var number), Is.True);
        Assert.That(number?.Value, Is.EqualTo(text));
        Assert.That(GlAccountNumber.Of(text), Is.EqualTo(number));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("ABCDEFGHIJ-1234567890")]
    [TestCase("1010-nzd")]
    [TestCase("1010 NZD")]
    [TestCase("1010_NZD")]
    [TestCase("1010-É")]
    [TestCase("1010\n")]
    public void Any_other_text_is_no_number(string? text)
    {
        Assert.That(GlAccountNumber.TryOf(text, out var number), Is.False);
        Assert.That(number, Is.Null);
        Assert.That(() => GlAccountNumber.Of(text!), Throws.ArgumentException);
    }

    private static IEnumerable<TestCaseData> Names()
    {
        yield return new TestCaseData("A").SetName("A name of one letter");
        yield return new TestCaseData("Customer deposits (NZD)").SetName("A name as the local bank has one");
        yield return new TestCaseData(new string('a', 70)).SetName("A name of 70 letters");
        yield return new TestCaseData(string.Concat(Enumerable.Repeat("😀", 70))).SetName("A name of 70 characters outside the basic plane");
    }

    [TestCaseSource(nameof(Names))]
    public void A_text_of_1_to_70_characters_is_a_name_and_is_kept_as_it_is(string text)
    {
        Assert.That(GlAccountName.TryOf(text, out var name), Is.True);
        Assert.That(name?.Value, Is.EqualTo(text));
    }

    private static IEnumerable<TestCaseData> NoNames()
    {
        yield return new TestCaseData(null).SetName("No text");
        yield return new TestCaseData(string.Empty).SetName("The empty text, for a name");
        yield return new TestCaseData(new string('a', 71)).SetName("A text of 71 letters");
        yield return new TestCaseData(string.Concat(Enumerable.Repeat("😀", 71))).SetName("A text of 71 characters outside the basic plane");
        yield return new TestCaseData("Customer\ndeposits").SetName("A text with a line feed");
        yield return new TestCaseData("Customer \ud83d").SetName("A text with half a character");
    }

    [TestCaseSource(nameof(NoNames))]
    public void Any_other_text_is_no_name(string? text)
    {
        Assert.That(GlAccountName.TryOf(text, out var name), Is.False);
        Assert.That(name, Is.Null);
        Assert.That(() => GlAccountName.Of(text!), Throws.ArgumentException);
    }

    [TestCase(GlAccountType.Asset, Side.Debit)]
    [TestCase(GlAccountType.Expense, Side.Debit)]
    [TestCase(GlAccountType.Liability, Side.Credit)]
    [TestCase(GlAccountType.Equity, Side.Credit)]
    [TestCase(GlAccountType.Income, Side.Credit)]
    public void The_type_says_which_side_raises_the_balance(GlAccountType type, Side side) => Assert.That(type.RaisedBy(), Is.EqualTo(side));

    [Test]
    public void Accounts_stand_only_under_a_liability() =>
        Assert.That(Enum.GetValues<GlAccountType>().Where(type => type.MayHaveSubledger()), Is.EqualTo(new[] { GlAccountType.Liability }));
}
