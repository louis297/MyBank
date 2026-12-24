using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R11: the name of who asks.</summary>
public sealed class AskedByTests
{
    [TestCase("l")]
    [TestCase("test-fixture")]
    [TestCase("Whānau Banking")]
    [TestCase("12345678901234567890123456789012345")]
    public void A_text_of_1_to_35_characters_is_a_name(string text)
    {
        Assert.That(AskedBy.TryOf(text, out var askedBy), Is.True);
        Assert.That(askedBy?.Name, Is.EqualTo(text));
        Assert.That(askedBy, Is.EqualTo(AskedBy.Of(text)));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("123456789012345678901234567890123456")]
    [TestCase("a😀")]
    public void Any_other_is_none(string? text)
    {
        Assert.That(AskedBy.TryOf(text, out var askedBy), Is.False);
        Assert.That(askedBy, Is.Null);
        Assert.That(() => AskedBy.Of(text!), Throws.ArgumentException);
    }
}
