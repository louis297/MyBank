using MyBank.Backends.NewCore.Domain;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.NewCore.Tests;

/// <summary>MG1 R10 to R14: what a posting line of an account becomes. The mapping alone, on lines that the tests make up.</summary>
public sealed class LineItemTests
{
    private static readonly BusinessDate Booked = BusinessDate.Of(2027, 3, 4);
    private static readonly BusinessDate Earlier = BusinessDate.Of(2027, 3, 2);
    private static readonly Money Amount = Money.Of(12.34m, Currency.FromCode("NZD"));

    /// <summary>The row of the table "A line becomes" for each posting kind that the ledger has. None is an unreadable item (R14).</summary>
    private static readonly Dictionary<PostingKind, MovementKind?> Kinds = new()
    {
        [PostingKind.Movement] = MovementKind.Ordinary,
        [PostingKind.Interest] = MovementKind.Interest,
        [PostingKind.Tax] = MovementKind.Tax,
        [PostingKind.Opening] = MovementKind.Ordinary,
        [PostingKind.Accrual] = null,
    };

    private static AccountLine Line(PostingKind kind = PostingKind.Movement, Side side = Side.Credit, int place = 2, long? reverses = null, string reference = "OP-1") => new(
        LineNumber.Of(7),
        side,
        Amount,
        PostingId.Of(8812),
        place,
        PostingReference.Of(reference),
        kind,
        Booked,
        Earlier,
        new DateTimeOffset(2027, 3, 4, 2, 0, 0, TimeSpan.Zero),
        Narrative.Of("For a person alone"),
        reverses is { } id ? PostingId.Of(id) : null);

    private static SourceReference Source(string id) => SourceReference.Of("newcore", id);

    [Test]
    public void The_tests_know_every_posting_kind_that_the_ledger_has() =>
        Assert.That(Kinds.Keys, Is.EquivalentTo(Enum.GetValues<PostingKind>()), "a new posting kind needs a row in the table of MG1 R10, or a word in R14");

    [Test]
    public void A_line_of_a_known_kind_is_a_movement_with_the_direction_of_its_side_its_amount_and_both_dates(
        [Values] PostingKind kind, [Values] Side side)
    {
        if (Kinds[kind] is not { } expected)
        {
            Assert.That(LineItem.Of(Line(kind, side)), Is.InstanceOf<UnreadableItem>());
            return;
        }

        Assert.That(
            LineItem.Of(Line(kind, side)),
            Is.EqualTo(Movement.Of(Source("8812.2"), side == Side.Credit ? Direction.Credit : Direction.Debit, Amount, Booked, Earlier, expected)));
    }

    /// <summary>MG3 R28: what a feed that starts on an account that was taken on begins with.</summary>
    [Test]
    public void The_line_of_an_opening_posting_is_an_ordinary_movement_with_no_booking_reference() =>
        Assert.That(
            LineItem.Of(Line(PostingKind.Opening, reference: "OPN-000001-A-57")),
            Is.EqualTo(Movement.Of(Source("8812.2"), Direction.Credit, Amount, Booked, Earlier, MovementKind.Ordinary)));

    [Test]
    public void A_line_of_a_reversal_is_an_undoing_of_the_line_at_the_same_place_whatever_its_kind_and_side(
        [Values] PostingKind kind, [Values] Side side, [Values(1, 2)] int place) =>
        Assert.That(
            LineItem.Of(Line(kind, side, place, reverses: 8790)),
            Is.EqualTo(Undoing.Of(Source($"8812.{place}"), Source($"8790.{place}"), Booked, Earlier)));

    [Test]
    public void A_movement_carries_its_posting_reference_as_the_booking_reference_when_it_has_the_form_of_one()
    {
        const string text = "MB-0123456789abcdef0123456789abcdef";

        Assert.That(((Movement)LineItem.Of(Line(reference: text))).BookingReference, Is.EqualTo(BookingReference.Of(text)));
    }

    [TestCase("OP-1")]
    [TestCase("MB-0123456789ABCDEF0123456789ABCDEF")]
    [TestCase("MB-0123456789abcdef")]
    [TestCase("mb-0123456789abcdef0123456789abcdef")]
    public void A_movement_of_any_other_posting_reference_carries_none(string text) =>
        Assert.That(((Movement)LineItem.Of(Line(reference: text))).BookingReference, Is.Null);

    [TestCase(PostingKind.Accrual, "Accrual")]
    [TestCase((PostingKind)99, "99")]
    public void A_line_of_a_kind_that_the_adapter_does_not_know_is_unreadable_with_its_source_reference_and_the_kind_in_the_reason(PostingKind kind, string name)
    {
        var item = LineItem.Of(Line(kind));

        Assert.That(item, Is.InstanceOf<UnreadableItem>());
        Assert.That(item.Source, Is.EqualTo(Source("8812.2")));
        Assert.That(((UnreadableItem)item).Reason, Does.Contain(name).And.Not.Contain("12.34").And.Not.Contain("person"));
    }
}
