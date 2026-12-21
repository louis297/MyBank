using MyBank.Backends.Port.Domain;

namespace MyBank.Backends.Port.Tests;

/// <summary>CH2 R17 and R18: an account number in the contract's one spelling, and an intake position.</summary>
public class AccountNumberAndPositionTests
{
    [Test]
    public void The_one_spelling_makes_an_account_number()
    {
        Assert.That(AccountNumber.Of("99-0001-0000045-000").Text, Is.EqualTo("99-0001-0000045-000"));
        Assert.That(AccountNumber.Of("99-0001-0000045-000"), Is.EqualTo(AccountNumber.Of(string.Concat("99-0001-", "0000045-000"))));
    }

    [TestCase("9900010000045000")]
    [TestCase("99-0001-0000045-00")]
    [TestCase("99-0001-0000045-000 ")]
    [TestCase("99-0001-000004A-000")]
    [TestCase("99-0001-0000045-0000")]
    [TestCase("")]
    [TestCase(null)]
    public void Another_form_makes_none(string? text)
    {
        Assert.That(AccountNumber.TryOf(text, out var account), Is.False);
        Assert.That(account, Is.Null);
        Assert.That(() => AccountNumber.Of(text), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void A_position_of_1_to_200_characters_is_made()
    {
        Assert.That(IntakePosition.Of("a").Text, Is.EqualTo("a"));
        Assert.That(IntakePosition.Of(new string('x', 200)).Text, Has.Length.EqualTo(200));
    }

    [TestCase(0)]
    [TestCase(201)]
    public void A_position_of_another_length_is_not_made(int length)
    {
        Assert.That(IntakePosition.TryOf(new string('x', length), out var position), Is.False);
        Assert.That(position, Is.Null);
        Assert.That(() => IntakePosition.Of(new string('x', length)), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => IntakePosition.Of(null), Throws.InstanceOf<ArgumentException>());
    }
}
