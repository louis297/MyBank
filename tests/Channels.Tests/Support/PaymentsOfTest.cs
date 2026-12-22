using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port.Domain;
using MyBank.Payments;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Payments.Tests.Support;
using MyBank.Primitives;

namespace MyBank.Channels.Tests.Support;

/// <summary>The payments module on the test database, with the canned booking backend: a test records its instructions through it.</summary>
internal sealed class PaymentsOfTest(string payments) : IDisposable
{
    private readonly AnsweredMeter _meter = new();

    public CannedBookingBackend Backend { get; } = new();

    /// <summary>What it knows of a booking (CH4 R26).</summary>
    public IKnownBookings Known { get; } = new KnownBookings(PaymentsStore.Contexts(payments));

    /// <summary>
    /// Takes an instruction for 600.00 NZD to Harbour Supplies Ltd, from a corporate customer of its own, which the
    /// backend books. Gives back the reference of its booking.
    /// </summary>
    public async Task<BookingReference> Booked(string account, string instructionId = "pay-1", string? reference = "Order 88")
    {
        var contexts = PaymentsStore.Contexts(payments);
        var time = new FakeTimeProvider(StoreFixture.Now);
        var answering = new Answering(contexts, Backend, time, _meter.Factory, NullLogger<Answering>.Instance);
        var instruction = new PaymentInstruction(
            StoreFixture.CustomerId(), instructionId, AccountNumber.Of(account), Money.Of(600m, Currency.FromCode("NZD")), new Payee("Harbour Supplies Ltd", "06-0501-0987654-001"), reference);
        Assert.That(
            await new InstructionTaking(contexts, answering, time, NullLogger<InstructionTaking>.Instance).Take(instruction, CancellationToken.None),
            Is.InstanceOf<TakingOutcome.Answered>());
        return Backend.Asked[^1].Reference;
    }

    public void Dispose() => _meter.Dispose();
}
