using MyBank.Backends.Port.Domain;
using MyBank.Payments.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Payments.Tests;

/// <summary>CH4 R32 and R33: the canned booking backend answers as a test says, and books one booking once.</summary>
public class CannedBookingBackendTests
{
    private static BookingRequest Debit(string digits = "5f7a0c1d2e3b4a5968778695a4b3c2d1", decimal amount = 600m)
    {
        BookingRequest? booking = null;
        Assert.That(
            () => booking = BookingRequest.Of(
                AccountNumber.Of("99-0001-0000002-000"), Direction.Debit, Money.Of(amount, Currency.FromCode("NZD")), BookingReference.Of("MB-" + digits)),
            Throws.Nothing);
        return booking!;
    }

    private static Task<BookingAnswer> Ask(CannedBookingBackend backend, BookingRequest booking) => backend.Book(booking, CancellationToken.None);

    [Test]
    public async Task It_gives_each_of_the_three_answers_and_tells_what_it_was_asked()
    {
        var backend = new CannedBookingBackend { Answer = new BookingAnswer.TryAgainLater("no answer in time") };
        var booking = Debit();

        Assert.That(await Ask(backend, booking), Is.EqualTo(new BookingAnswer.TryAgainLater("no answer in time")));
        backend.Answer = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);
        Assert.That(await Ask(backend, booking), Is.EqualTo(new BookingAnswer.Refused(RefusalReason.InsufficientFunds)));
        Assert.That(backend.Held, Is.Empty);
        backend.Answer = new BookingAnswer.Booked();
        Assert.That(await Ask(backend, booking), Is.EqualTo(new BookingAnswer.Booked()));

        Assert.That(backend.Asked, Is.EqualTo(new[] { booking, booking, booking }));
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
