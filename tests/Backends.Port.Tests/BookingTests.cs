using MyBank.Backends.Port.Domain;
using MyBank.Primitives;
using static MyBank.Backends.Port.Tests.Values;

namespace MyBank.Backends.Port.Tests;

/// <summary>CH4 R30 to R34 and CH10 R5: a booking, its reference, the reasons of a refusal, and the reference on a movement.</summary>
public class BookingTests
{
    private const string Good = "MB-5f7a0c1d2e3b4a5968778695a4b3c2d1";

    private static BookingReference? Reference(string? text)
    {
        BookingReference? reference = null;
        var made = false;
        Assert.That(() => made = BookingReference.TryOf(text, out reference), Throws.Nothing);
        Assert.That(made, Is.EqualTo(reference is not null));
        return reference;
    }

    [Test]
    public void MB_and_32_hexadecimal_digits_in_lower_case_make_a_booking_reference()
    {
        Assert.That(Reference(Good)?.Text, Is.EqualTo(Good));
        Assert.That(BookingReference.Of(Good).ToString(), Is.EqualTo(Good));
    }

    [TestCase("GEN-20261101-00105")]
    [TestCase("CHK-T-bdc4a3e9-2")]
    [TestCase("MB-5f7a0c1d2e3b4a5968778695a4b3c2d")]
    [TestCase("MB-5f7a0c1d2e3b4a5968778695a4b3c2d10")]
    [TestCase("MB-5f7A0c1d2e3b4a5968778695a4b3c2d1")]
    [TestCase("MB-5f7g0c1d2e3b4a5968778695a4b3c2d1")]
    [TestCase("mb-5f7a0c1d2e3b4a5968778695a4b3c2d1")]
    [TestCase("")]
    [TestCase(null)]
    public void Another_text_makes_none(string? text)
    {
        Assert.That(Reference(text), Is.Null);
        Assert.That(() => BookingReference.Of(text), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Two_booking_references_are_equal_when_their_texts_are()
    {
        Assert.That(Reference(Good), Is.EqualTo(Reference(string.Concat("MB-", Good[3..]))));
        Assert.That(Reference(Good), Is.Not.EqualTo(Reference("MB-" + new string('0', 32))));
    }

    [Test]
    public void The_booking_reference_is_part_of_the_content_of_a_movement()
    {
        static Movement Debit(BookingReference? reference) =>
            Movement.Of(Source("1"), Direction.Debit, Money.Of(600m, Nzd), Date, Date, MovementKind.Ordinary, reference);

        var one = Reference(Good);
        var other = Reference("MB-" + new string('0', 32));

        Assert.That(Debit(one).BookingReference, Is.EqualTo(one));
        Assert.That(Debit(null).BookingReference, Is.Null);
        Assert.That(Debit(one), Is.EqualTo(Debit(Reference(Good))));
        Assert.That(Debit(one), Is.Not.EqualTo(Debit(other)));
        Assert.That(Debit(one), Is.Not.EqualTo(Debit(null)));
    }

    [Test]
    public void A_booking_keeps_what_it_was_given_and_is_not_made_of_an_amount_that_is_not_above_zero()
    {
        var account = AccountNumber.Of("99-0001-0000002-000");
        BookingRequest Ask(decimal amount) => BookingRequest.Of(account, Direction.Debit, Money.Of(amount, Nzd), Reference(Good)!);

        var booking = Ask(600m);

        Assert.That((booking.Account, booking.Direction, booking.Amount), Is.EqualTo((account, Direction.Debit, Money.Of(600m, Nzd))));
        Assert.That(booking.Reference.Text, Is.EqualTo(Good));
        Assert.That(() => Ask(0m), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => Ask(-1m), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void A_refusal_has_one_of_five_reasons_of_the_banks_own_and_is_equal_to_another_with_the_same()
    {
        var reasons = Enum.GetValues<RefusalReason>();

        Assert.That(
            reasons.Select(reason => reason.ToString()),
            Is.EqualTo(new[] { "InsufficientFunds", "AccountClosed", "AccountBlocked", "UnknownAccount", "CurrencyDiffers" }));
        Assert.That(reasons.Select(reason => reason.ToString()), Has.None.Contains("Fineract").IgnoreCase);
        foreach (var reason in reasons)
        {
            var refused = new BookingAnswer.Refused(reason);
            Assert.That(refused.Reason, Is.EqualTo(reason));
            Assert.That(refused, Is.EqualTo(new BookingAnswer.Refused(reason)));
            Assert.That(reasons.Where(other => refused == new BookingAnswer.Refused(other)), Is.EqualTo(new[] { reason }));
        }
    }
}
