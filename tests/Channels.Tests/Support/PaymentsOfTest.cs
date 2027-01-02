using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port.Domain;
using MyBank.Payments;
using MyBank.Payments.Clearing;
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
            await new InstructionTaking(contexts, answering, new GateOfTest(), time, NullLogger<InstructionTaking>.Instance).Take(instruction, CancellationToken.None),
            Is.InstanceOf<TakingOutcome.Answered>());
        return Backend.Asked[^1].Reference;
    }

    /// <summary>
    /// Injects an inward payment of 250.00 NZD from Aroha Ngāta. Gives back the reference of its credit, which waits for a
    /// settlement window.
    /// </summary>
    public async Task<BookingReference> Inward(string account, string? reference = "INV 20417")
    {
        var contexts = PaymentsStore.Contexts(payments);
        var payment = new InwardPayment(AccountNumber.Of(account), Money.Of(250m, Currency.FromCode("NZD")), new Payer("Aroha Ngāta", "12-3456-0123456-000"), reference);
        var injected = (InjectOutcome.Recorded)await new InwardPaymentInjecting(contexts, new FakeTimeProvider(StoreFixture.Now), NullLogger<InwardPaymentInjecting>.Instance)
            .Inject(NewRequest(), payment, "ana", CancellationToken.None);
        await using var context = contexts.Create();
        return BookingReference.Of(await context.Bookings.Where(row => row.InwardPaymentId == injected.InwardPaymentId).Select(row => row.BookingReference).SingleAsync());
    }

    /// <summary>
    /// Says that the payment of a debit comes back. Gives back the reference of the credit that sends it back. The test
    /// itself marks the payment sent: a tick of clearing would take the payments of every test on the shared database.
    /// </summary>
    public async Task<BookingReference> ComesBack(BookingReference debit, string reason = "AC04")
    {
        var contexts = PaymentsStore.Contexts(payments);
        var time = new FakeTimeProvider(StoreFixture.Now);
        var window = (RequestWindowOutcome.Recorded)await new WindowRequesting(contexts, time, NullLogger<WindowRequesting>.Instance).Request(NewRequest(), "ana", CancellationToken.None);
        await using var context = contexts.Create();
        var paymentId = await context.Bookings.Where(row => row.BookingReference == debit.Text).Select(row => row.PaymentId).SingleAsync();
        await context.States.Where(row => row.PaymentId == paymentId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, "sent").SetProperty(row => row.WindowNumber, window.WindowNumber));
        Assert.That(
            await new ReturnRecording(contexts, time, NullLogger<ReturnRecording>.Instance).Record(NewRequest(), paymentId!, ReturnReason.Of(reason), "ana", CancellationToken.None),
            Is.InstanceOf<ReturnOutcome.Recorded>());
        return BookingReference.Of(await context.Bookings.Where(row => row.PaymentId == paymentId && row.Direction == "credit").Select(row => row.BookingReference).SingleAsync());
    }

    /// <summary>
    /// Sends the inward payment of a credit back, by a return instruction of a corporate customer of its own, which the backend
    /// books. Gives back the reference of its debit.
    /// </summary>
    public async Task<BookingReference> SentBack(string account, BookingReference credit, string instructionId = "ret-1")
    {
        var contexts = PaymentsStore.Contexts(payments);
        var time = new FakeTimeProvider(StoreFixture.Now);
        var taking = new ReturnTaking(contexts, new Answering(contexts, Backend, time, _meter.Factory, NullLogger<Answering>.Instance), new GateOfTest(), time, NullLogger<ReturnTaking>.Instance);
        var instruction = new ReturnInstruction(StoreFixture.CustomerId(), instructionId, AccountNumber.Of(account), Guid.NewGuid().ToString("N"));
        Assert.That(
            await taking.Take(instruction, credit, CancellationToken.None),
            Is.InstanceOf<TakingOutcome.Answered>().With.Property("Answer").EqualTo(new PaymentAnswer.Accepted()));
        return Backend.Asked[^1].Reference;
    }

    /// <summary>
    /// Recalls the inward payment of a credit, which the backend books. Gives back the reference of its debit. The test itself
    /// marks the credit booked: a tick of clearing would take the payments of every test on the shared database.
    /// </summary>
    public async Task<BookingReference> Recalled(BookingReference credit)
    {
        var contexts = PaymentsStore.Contexts(payments);
        var time = new FakeTimeProvider(StoreFixture.Now);
        var window = (RequestWindowOutcome.Recorded)await new WindowRequesting(contexts, time, NullLogger<WindowRequesting>.Instance).Request(NewRequest(), "ana", CancellationToken.None);
        await using var context = contexts.Create();
        await context.ClearingBookings.Where(row => row.BookingReference == credit.Text)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, "booked").SetProperty(row => row.WindowNumber, window.WindowNumber));
        var inwardPaymentId = await context.Bookings.Where(row => row.BookingReference == credit.Text).Select(row => row.InwardPaymentId).SingleAsync();
        Assert.That(
            await new Recalling(contexts, Backend, new GateOfTest(), time, _meter.Factory, NullLogger<Recalling>.Instance).Recall(NewRequest(), inwardPaymentId!, "ana", CancellationToken.None),
            Is.InstanceOf<RecallOutcome.Recalled>());
        return Backend.Asked[^1].Reference;
    }

    /// <summary>An instruction that the backend has not answered for: it is waiting work (CH7 R30).</summary>
    public async Task LeftWaiting(string account)
    {
        var contexts = PaymentsStore.Contexts(payments);
        var time = new FakeTimeProvider(StoreFixture.Now);
        var answering = new Answering(contexts, Backend, time, _meter.Factory, NullLogger<Answering>.Instance);
        var instruction = new PaymentInstruction(
            StoreFixture.CustomerId(), "pay-waits", AccountNumber.Of(account), Money.Of(600m, Currency.FromCode("NZD")), new Payee("Harbour Supplies Ltd", "06-0501-0987654-001"), null);
        await WithNoAnswer(async () => Assert.That(
            await new InstructionTaking(contexts, answering, new GateOfTest(), time, NullLogger<InstructionTaking>.Instance).Take(instruction, CancellationToken.None),
            Is.EqualTo(new TakingOutcome.TryAgainLater())));
    }

    /// <summary>A recall that the backend has not answered for, of the inward payment of a credit, which it has booked before.</summary>
    public async Task RecallLeftWaiting(BookingReference credit)
    {
        var contexts = PaymentsStore.Contexts(payments);
        await Set(credit, "booked");
        await using var context = contexts.Create();
        var inwardPaymentId = await context.Bookings.Where(row => row.BookingReference == credit.Text).Select(row => row.InwardPaymentId).SingleAsync();
        await WithNoAnswer(async () => Assert.That(
            await new Recalling(contexts, Backend, new GateOfTest(), new FakeTimeProvider(StoreFixture.Now), _meter.Factory, NullLogger<Recalling>.Instance)
                .Recall(NewRequest(), inwardPaymentId!, "ana", CancellationToken.None),
            Is.EqualTo(new RecallOutcome.TryAgainLater())));
    }

    /// <summary>Puts a clearing booking in a state, in a window of its own.</summary>
    public async Task Set(BookingReference credit, string state)
    {
        var contexts = PaymentsStore.Contexts(payments);
        var window = (RequestWindowOutcome.Recorded)await new WindowRequesting(contexts, new FakeTimeProvider(StoreFixture.Now), NullLogger<WindowRequesting>.Instance)
            .Request(NewRequest(), "ana", CancellationToken.None);
        await using var context = contexts.Create();
        await context.ClearingBookings.Where(row => row.BookingReference == credit.Text)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, state).SetProperty(row => row.WindowNumber, window.WindowNumber));
    }

    private async Task WithNoAnswer(Func<Task> asks)
    {
        Backend.Answer = new BookingAnswer.TryAgainLater("no answer in this test");
        await asks();
        Backend.Answer = new BookingAnswer.Booked();
    }

    private static RequestId NewRequest() => RequestId.Of(Guid.NewGuid().ToString("N"));

    public void Dispose() => _meter.Dispose();
}
