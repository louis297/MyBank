using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Tests.Support;

namespace MyBank.Payments.Tests;

/// <summary>CH5 R22: what the payments module knows of the credits of clearing, each test on a fresh database.</summary>
public sealed class KnownClearingBookingsTests : ClearingFixture
{
    private static readonly BookingReference Nobodys = BookingReference.Of(BookingReference.Prefix + new string('0', BookingReference.Digits));

    protected override bool OnAFreshDatabase => true;

    [Test]
    public async Task Of_the_credit_of_an_inward_payment_it_knows_who_paid_and_no_end_to_end_id()
    {
        var payment = Inward();
        await Inject(NewRequest(), payment);
        var reference = await CreditOf(payment);
        var expected = new KnownBooking(
            payment.Account, Direction.Credit, Nzd(250m), EndToEndId: null, new Counterparty(payment.Payer.Name, payment.Payer.Account), "INV 20417", Returns: null, ReturnReason: null);
        Assert.That((await ClearingOf(payment)).State, Is.EqualTo("waiting"));
        Assert.That(await Known(reference), Is.EqualTo(new[] { expected }));

        await AskForWindow();
        await StartClearing();

        Assert.That((await ClearingOf(payment)).State, Is.EqualTo("booked"));
        Assert.That(await Known(reference), Is.EqualTo(new[] { expected }));
    }

    [Test]
    public async Task An_inward_payment_with_no_reference_has_none()
    {
        var payment = Inward() with { Reference = null };
        await Inject(NewRequest(), payment);

        var known = (await Known(await CreditOf(payment))).Single();

        Assert.That(known, Is.Not.Null);
        Assert.That(known!.Reference, Is.Null);
    }

    [Test]
    public async Task Of_the_credit_that_sends_a_payment_back_it_knows_the_debit_and_the_reason()
    {
        var (paymentId, _, host) = await Sent();
        var instruction = (await TheOne()).Record.Content();
        await Return(NewRequest(), paymentId);
        var debit = Backend.Asked[0].Reference;
        var credit = BookingReference.Of((await Credit()).Booking.BookingReference);
        var expected = new KnownBooking(
            instruction.Account, Direction.Credit, Nzd(600m), instruction.InstructionId, new Counterparty(instruction.Payee.Name, instruction.Payee.Account), "Order 88",
            debit, ReturnReason.Of("AC04"));
        Assert.That(await Known(credit), Is.EqualTo(new[] { expected }));

        await AskForWindow();
        await Tick(host);

        Assert.That((await Credit()).Clearing.State, Is.EqualTo("booked"));
        Assert.That(await Known(credit), Is.EqualTo(new[] { expected }));
        Assert.That(await Known(debit), Is.EqualTo(new[] { expected with { Direction = Direction.Debit, Returns = null, ReturnReason = null } }));
    }

    [Test]
    public async Task For_each_reference_there_is_an_answer_in_the_order_asked()
    {
        await Take(Instruction());
        var payment = Inward();
        await Inject(NewRequest(), payment);

        var known = await Known(Backend.Asked.Single().Reference, await CreditOf(payment), Nobodys);

        Assert.That(known.Select(booking => booking?.Direction), Is.EqualTo(new Direction?[] { Direction.Debit, Direction.Credit, null }));
        Assert.That(known[1]!.Account, Is.EqualTo(payment.Account));
    }

    private async Task<BookingReference> CreditOf(InwardPayment payment) =>
        BookingReference.Of((await InwardInStore(payment.Account)).Single().Bookings.Single().BookingReference);

    private Task<IReadOnlyList<KnownBooking?>> Known(params BookingReference[] references) => new KnownBookings(Contexts).Of(references, CancellationToken.None);
}
