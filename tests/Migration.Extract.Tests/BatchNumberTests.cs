using MyBank.Migration.Extract.Domain;

namespace MyBank.Migration.Extract.Tests;

/// <summary>MG9 R1: a batch number, as an argument spells it.</summary>
public sealed class BatchNumberTests
{
    [TestCase("1", 1)]
    [TestCase("42", 42)]
    [TestCase("999999", 999_999)]
    public void A_batch_number_is_a_whole_number_up_to_999999(string text, int value) => Assert.That(BatchNumber.Read(text)?.Value, Is.EqualTo(value));

    [TestCase("0")]
    [TestCase("1000000")]
    [TestCase("99999999999999999999")]
    [TestCase("-1")]
    [TestCase("+1")]
    [TestCase("01")]
    [TestCase("1.0")]
    [TestCase(" 1")]
    [TestCase("1 ")]
    [TestCase("1,000")]
    [TestCase("one")]
    [TestCase("１")]
    [TestCase("")]
    public void Another_text_is_none(string text) => Assert.That(BatchNumber.Read(text), Is.Null);
}
