using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Tests;

/// <summary>MG3 R4, R5, R6 and R8: what the domain code of the ledger knows of a taking on.</summary>
public sealed class OpeningRulesTests
{
    [Test]
    public void The_word_of_the_kind_is_opening_and_is_read_back_as_the_kind()
    {
        Assert.That(() => StoreWords.Of(PostingKind.Opening), Is.EqualTo("opening"));
        Assert.That(() => StoreWords.PostingKindOf("opening"), Is.EqualTo(PostingKind.Opening));
    }

    [TestCase(1, "000001")]
    [TestCase(7, "000007")]
    [TestCase(999_999, "999999")]
    public void A_batch_number_is_a_whole_number_from_1_to_999999_and_writes_itself_as_six_digits(int value, string text)
    {
        Assert.That(() => BatchNumber.TryOf(value, out _), Is.True);
        Assert.That(BatchNumber.Of(value).Value, Is.EqualTo(value));
        Assert.That(BatchNumber.Of(value).ToString(), Is.EqualTo(text));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(1_000_000)]
    public void Any_other_number_is_none(int value)
    {
        Assert.That(() => BatchNumber.TryOf(value, out _), Is.False);
        Assert.That(() => BatchNumber.Of(value), Throws.InstanceOf<ArgumentOutOfRangeException>());
    }

    [TestCase(5, true)]
    [TestCase(4, false)]
    [TestCase(6, false)]
    [TestCase(7, false)]
    public void What_is_taken_on_holds_as_at_the_day_before_the_business_date(int asAt, bool isIt) =>
        Assert.That(() => DayAsAt.IsTheDayBefore(BusinessDate.Of(2026, 12, asAt), BusinessDate.Of(2026, 12, 6)), Is.EqualTo(isIt));

    [Test]
    public void The_day_before_is_counted_by_the_calendar_over_the_end_of_a_year() =>
        Assert.That(() => DayAsAt.IsTheDayBefore(BusinessDate.Of(2026, 12, 31), BusinessDate.Of(2027, 1, 1)), Is.True);

    [Test]
    public void The_references_name_the_batch_and_the_account_or_the_GL_account()
    {
        Assert.That(() => OpeningReferences.OfAnAccount(BatchNumber.Of(1), AccountId.Of(57)).Value, Is.EqualTo("OPN-000001-A-57"));
        Assert.That(() => OpeningReferences.OfAGlAccount(BatchNumber.Of(1), GlAccountNumber.Of("1010-NZD")).Value, Is.EqualTo("OPN-000001-G-1010-NZD"));
        Assert.That(() => OpeningReferences.OfAPageOfInterest(BatchNumber.Of(1), AccountId.Of(57)).Value, Is.EqualTo("OPN-000001-I-57"));
    }

    [Test]
    public void A_reference_has_room_for_an_account_id_of_16_digits_and_for_every_GL_account_number()
    {
        var longest = AccountId.Of(9_999_999_999_999_999);
        Assert.That(() => OpeningReferences.OfAnAccount(BatchNumber.Of(999_999), longest).Value, Is.EqualTo("OPN-999999-A-9999999999999999"));
        Assert.That(() => OpeningReferences.OfAPageOfInterest(BatchNumber.Of(999_999), longest).Value, Is.EqualTo("OPN-999999-I-9999999999999999"));
        Assert.That(() => OpeningReferences.OfAGlAccount(BatchNumber.Of(1), GlAccountNumber.Of("ABCDEFGHIJ-123456789")).Value, Is.EqualTo("OPN-000001-G-ABCDEFGHIJ-123456789"));
    }

    [Test]
    public void An_account_id_of_17_digits_makes_no_reference()
    {
        var tooLong = AccountId.Of(10_000_000_000_000_000);
        Assert.That(() => OpeningReferences.OfAnAccount(BatchNumber.Of(1), tooLong), Throws.ArgumentException);
        Assert.That(() => OpeningReferences.OfAPageOfInterest(BatchNumber.Of(1), tooLong), Throws.ArgumentException);
    }

    [Test]
    public void No_reference_of_a_taking_on_is_one_of_an_operator_of_a_booking_or_of_interest([Values("OP-", "MB-", "INT-")] string other)
    {
        Assert.That(() => OpeningReferences.OfAnAccount(BatchNumber.Of(1), AccountId.Of(57)).Value, Does.StartWith(OpeningReferences.Prefix).And.Not.StartWith(other));
        Assert.That(() => OpeningReferences.OfAGlAccount(BatchNumber.Of(1), GlAccountNumber.Of("1010-NZD")).Value, Does.StartWith(OpeningReferences.Prefix).And.Not.StartWith(other));
        Assert.That(() => OpeningReferences.OfAPageOfInterest(BatchNumber.Of(1), AccountId.Of(57)).Value, Does.StartWith(OpeningReferences.Prefix).And.Not.StartWith(other));
    }
}
