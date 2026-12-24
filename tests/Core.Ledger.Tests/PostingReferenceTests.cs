using MyBank.Core.Ledger.Domain;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R11: the form of a posting reference.</summary>
public sealed class PostingReferenceTests
{
    [TestCase("OP-1")]
    [TestCase("MB-0123456789abcdef0123456789abcdef")]
    [TestCase("abcdefghijklmnopqrstuvwxyzABCDEFGHI")]
    public void A_text_of_1_to_35_letters_digits_and_hyphens_is_a_reference(string text)
    {
        Assert.That(PostingReference.TryOf(text, out var reference), Is.True);
        Assert.That(reference?.Value, Is.EqualTo(text));
        Assert.That(PostingReference.Of(text), Is.EqualTo(reference));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("abcdefghijklmnopqrstuvwxyzABCDEFGHIJ")]
    [TestCase("OP 1")]
    [TestCase("OP_1")]
    [TestCase("OP-é")]
    public void Any_other_text_is_none(string? text)
    {
        Assert.That(PostingReference.TryOf(text, out var reference), Is.False);
        Assert.That(reference, Is.Null);
        Assert.That(() => PostingReference.Of(text!), Throws.ArgumentException);
    }

    [Test]
    public void Two_that_differ_in_the_case_of_a_letter_are_two() => Assert.That(PostingReference.Of("abc"), Is.Not.EqualTo(PostingReference.Of("ABC")));
}
