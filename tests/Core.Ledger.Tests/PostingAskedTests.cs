using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL3 R11, R12 and R18: what a caller gives of a posting.</summary>
public sealed class PostingAskedTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly GlAccountNumber Cash = GlAccountNumber.Of("1010-NZD");

    [TestCase(0.01, true)]
    [TestCase(0, false)]
    [TestCase(-1, false)]
    public void A_line_is_of_an_amount_above_zero(decimal amount, bool isLine)
    {
        Assert.That(PostingLine.TryOf(Cash, Side.Debit, Money.Of(amount, Nzd), null, null, out var line), Is.EqualTo(isLine));
        Assert.That(line?.Amount, Is.EqualTo(isLine ? Money.Of(amount, Nzd) : null));
    }

    [TestCase(false, false, true)]
    [TestCase(true, true, true)]
    [TestCase(true, false, false)]
    [TestCase(false, true, false)]
    public void A_line_names_an_account_with_its_line_number_or_neither(bool namesAccount, bool hasLineNumber, bool isLine)
    {
        var (account, number) = (namesAccount ? AccountId.Of(7001) : null, hasLineNumber ? LineNumber.Of(1) : null);

        Assert.That(PostingLine.TryOf(Cash, Side.Credit, Money.Of(1m, Nzd), account, number, out var line), Is.EqualTo(isLine));

        Assert.That((line?.Account, line?.LineNumber), Is.EqualTo(isLine ? (account, number) : (null, null)));
    }

    [TestCase(1, true)]
    [TestCase(long.MaxValue, true)]
    [TestCase(0, false)]
    [TestCase(-1, false)]
    public void The_id_of_an_account_a_line_number_and_a_posting_id_are_whole_numbers_from_1(long value, bool isOne)
    {
        Assert.That(AccountId.TryOf(value, out var account), Is.EqualTo(isOne));
        Assert.That(LineNumber.TryOf(value, out var number), Is.EqualTo(isOne));
        Assert.That(PostingId.TryOf(value, out var posting), Is.EqualTo(isOne));
        Assert.That((account?.Value, number?.Value, posting?.Value), Is.EqualTo(isOne ? (value, value, value) : ((long?)null, (long?)null, (long?)null)));
    }

    private static IEnumerable<TestCaseData> Narratives()
    {
        yield return new TestCaseData(new string('a', 140), true).SetName("A narrative of 140 letters");
        yield return new TestCaseData(string.Concat(Enumerable.Repeat("😀", 140)), true).SetName("A narrative of 140 characters outside the basic plane");
        yield return new TestCaseData(null, false).SetName("No narrative at all");
        yield return new TestCaseData(string.Empty, false).SetName("The empty text, for a narrative");
        yield return new TestCaseData(new string('a', 141), false).SetName("A text of 141 letters");
        yield return new TestCaseData("Capital\tpaid in", false).SetName("A text with a tab");
    }

    [TestCaseSource(nameof(Narratives))]
    public void A_narrative_is_1_to_140_characters_and_none_a_control_character(string? text, bool isNarrative)
    {
        Assert.That(Narrative.TryOf(text, out var narrative), Is.EqualTo(isNarrative));
        Assert.That(narrative?.Value, Is.EqualTo(isNarrative ? text : null));
    }

    [Test]
    public void The_words_of_the_types_the_sides_and_the_kind_are_read_back_to_their_values()
    {
        Assert.That(Enum.GetValues<GlAccountType>().Select(StoreWords.Of), Is.EqualTo(new[] { "asset", "liability", "equity", "income", "expense" }));
        Assert.That(Enum.GetValues<GlAccountType>().Select(type => StoreWords.GlAccountTypeOf(StoreWords.Of(type))), Is.EqualTo(Enum.GetValues<GlAccountType>()));
        Assert.That(Enum.GetValues<Side>().Select(StoreWords.Of), Is.EqualTo(new[] { "debit", "credit" }));
        Assert.That(Enum.GetValues<Side>().Select(side => StoreWords.SideOf(StoreWords.Of(side))), Is.EqualTo(Enum.GetValues<Side>()));
        Assert.That(Enum.GetValues<PostingKind>().Select(StoreWords.Of), Is.EqualTo(new[] { "movement", "accrual", "interest", "tax", "opening" }));
        Assert.That(Enum.GetValues<PostingKind>().Select(kind => StoreWords.PostingKindOf(StoreWords.Of(kind))), Is.EqualTo(Enum.GetValues<PostingKind>()));
    }

    [Test]
    public void Another_word_is_read_to_none()
    {
        Assert.That(() => StoreWords.PostingKindOf("Movement"), Throws.InvalidOperationException);
        Assert.That(() => StoreWords.PostingKindOf("fee"), Throws.InvalidOperationException);
        Assert.That(() => StoreWords.GlAccountTypeOf("asset "), Throws.InvalidOperationException);
        Assert.That(() => StoreWords.SideOf("Debit"), Throws.InvalidOperationException);
    }
}
