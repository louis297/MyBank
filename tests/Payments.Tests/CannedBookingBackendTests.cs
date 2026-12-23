using MyBank.Backends.Port.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R32 and R33, CH10 R46: the canned booking backend answers as a test says, and books one booking once.</summary>
public class CannedBookingBackendTests
{
    private static BookingRequest Debit(string digits = "5f7a0c1d2e3b4a5968778695a4b3c2d1", decimal amount = 600m) => Booking(Direction.Debit, digits, amount);

    private static BookingRequest Booking(Direction direction, string digits, decimal amount)
    {
        BookingRequest? booking = null;
        Assert.That(
            () => booking = BookingRequest.Of(
                AccountNumber.Of("99-0001-0000002-000"), direction, Money.Of(amount, Currency.FromCode("NZD")), BookingReference.Of("MB-" + digits)),
            Throws.Nothing);
        return booking!;
    }

    private static Task<BookingAnswer> Ask(CannedBookingBackend backend, BookingRequest booking) => backend.Book(booking, CancellationToken.None);

    [TestCase(Direction.Debit)]
    [TestCase(Direction.Credit)]
    public async Task It_gives_each_of_the_three_answers_and_each_reason_and_tells_what_it_was_asked(Direction direction)
    {
        var backend = new CannedBookingBackend { Answer = new BookingAnswer.TryAgainLater("no answer in time") };
        var booking = Booking(direction, "5f7a0c1d2e3b4a5968778695a4b3c2d1", 600m);

        Assert.That(await Ask(backend, booking), Is.EqualTo(new BookingAnswer.TryAgainLater("no answer in time")));
        foreach (var reason in Enum.GetValues<RefusalReason>())
        {
            backend.Answer = new BookingAnswer.Refused(reason);
            Assert.That(await Ask(backend, booking), Is.EqualTo(new BookingAnswer.Refused(reason)));
        }

        Assert.That(backend.Held, Is.Empty);
        backend.Answer = new BookingAnswer.Booked();
        Assert.That(await Ask(backend, booking), Is.EqualTo(new BookingAnswer.Booked()));

        Assert.That(backend.Asked, Is.EqualTo(Enumerable.Repeat(booking, 7)));
    }

    [Test]
    public async Task A_booking_it_holds_is_booked_again_and_held_once_and_another_under_its_reference_is_not()
    {
        var backend = new CannedBookingBackend();
        await Ask(backend, Debit());
        backend.Answer = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);

        Assert.That(await Ask(backend, Debit()), Is.EqualTo(new BookingAnswer.Booked()));
        Assert.That(await Ask(backend, Debit(amount: 600.01m)), Is.InstanceOf<BookingAnswer.TryAgainLater>());
        Assert.That(backend.Held, Is.EqualTo(new[] { Debit() }));
    }
}
