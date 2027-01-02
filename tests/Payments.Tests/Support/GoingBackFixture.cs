using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;

namespace MyBank.Payments.Tests.Support;

/// <summary>An inward payment whose credit is booked, so that its account holds the money and its entry can be named.</summary>
public sealed record Arrived(string Id, InwardPayment Payment, BookingReference Credit);

/// <summary>What every test of an inward payment that goes back has (CH6): inward payments that arrived, and return instructions.</summary>
public abstract class GoingBackFixture : ClearingFixture
{
    private readonly List<AccountNumber> _accounts = [];

    protected static readonly TakingOutcome Later = new TakingOutcome.TryAgainLater();
    protected static readonly TakingOutcome OtherContent = new TakingOutcome.UsedWithOtherContent();
    protected static readonly BookingAnswer OutOfReach = new BookingAnswer.TryAgainLater("the canned backend is out of reach");
    protected static readonly BookingAnswer Booked = new BookingAnswer.Booked();
    protected static readonly BookingAnswer Refused = new BookingAnswer.Refused(RefusalReason.InsufficientFunds);

    /// <summary>The four reasons of CH10: every reason of a refusal but the lack of money, each with its word and its code.</summary>
    protected static readonly object[] TheFourReasons =
    [
        new object[] { RefusalReason.AccountClosed, "accountClosed", "AC04" },
        new object[] { RefusalReason.AccountBlocked, "accountBlocked", "AC06" },
        new object[] { RefusalReason.UnknownAccount, "unknownAccount", "AC01" },
        new object[] { RefusalReason.CurrencyDiffers, "currencyDiffers", "AM03" },
    ];

    /// <summary>
    /// Injects an inward payment, whose credit a settled window has booked. The test writes that itself: a tick of clearing
    /// would take the payments of every test on the shared database.
    /// </summary>
    protected async Task<Arrived> Arrives(InwardPayment? payment = null)
    {
        var (id, content, credit) = await Injected(payment);
        var window = await AskForWindow();
        await using var context = Contexts.Create();
        await context.Windows.Where(row => row.WindowNumber == window)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, "settled").SetProperty(row => row.CutOffAt, Now).SetProperty(row => row.SettledAt, Now));
        await context.ClearingBookings.Where(row => row.BookingReference == credit.Text)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.State, "booked").SetProperty(row => row.WindowNumber, window));
        return new Arrived(id, content, credit);
    }

    /// <summary>Injects an inward payment, whose credit waits for a window.</summary>
    protected async Task<Arrived> Injected(InwardPayment? payment = null)
    {
        var content = payment ?? Inward();
        lock (_accounts)
        {
            _accounts.Add(content.Account);
        }

        var id = ((InjectOutcome.Recorded)await Inject(NewRequest(), content)).InwardPaymentId;
        var kept = (await InwardInStore(content.Account)).Single(inward => inward.Record.InwardPaymentId == id);
        return new Arrived(id, content, BookingReference.Of(kept.Bookings.Single().BookingReference));
    }

    /// <summary>A return instruction for an inward payment, under an instruction id and with an entry id drawn for the test.</summary>
    protected ReturnInstruction ReturnFor(Arrived inward) => new(
        Customer, "ret-" + RandomNumberGenerator.GetHexString(16, lowercase: true), inward.Payment.Account, RandomNumberGenerator.GetHexString(32, lowercase: true));

    protected ReturnTaking Returning() => Returning(Backend);

    protected ReturnTaking Returning(IBackendBooking? backend) => new(
        Contexts, new Answering(Contexts, backend, Time, Meter.Factory, Logger<Answering>()), Gate, Time, Logger<ReturnTaking>());

    /// <summary>Sends an inward payment back: the channel layer found its credit on the entry.</summary>
    protected Task<TakingOutcome> SendBack(ReturnInstruction instruction, Arrived inward) => SendBack(instruction, inward.Credit);

    protected Task<TakingOutcome> SendBack(ReturnInstruction instruction, BookingReference? found) => Returning().Take(instruction, found, CancellationToken.None);

    protected Recalling Recalling(IBackendBooking? backend) => new(Contexts, backend, Gate, Time, Meter.Factory, Logger<Recalling>());

    protected Task<RecallOutcome> Recall(RequestId request, string inwardPaymentId, CancellationToken cancellationToken = default) =>
        Recalling(Backend).Recall(request, inwardPaymentId, Operator, cancellationToken);

    protected async Task<KeptInward> InStore(Arrived inward) => (await InwardInStore(inward.Payment.Account)).Single(kept => kept.Record.InwardPaymentId == inward.Id);

    /// <summary>What the store holds of the instruction, or null.</summary>
    protected async Task<Kept?> InStore(Instruction instruction) =>
        (await InStore(instruction.CorporateCustomerId)).SingleOrDefault(kept => kept.Record.InstructionId == instruction.InstructionId);

    protected async Task<string> PaymentIdOf(Instruction instruction)
    {
        var kept = await InStore(instruction);
        Assert.That(kept, Is.Not.Null, "the instruction is recorded");
        return kept!.Record.PaymentId;
    }

    protected static TakingOutcome Accepted(string paymentId) => new TakingOutcome.Answered(paymentId, new PaymentAnswer.Accepted());

    protected static TakingOutcome Rejected(string paymentId, string reason) => new TakingOutcome.Answered(paymentId, new PaymentAnswer.Rejected(reason));

    /// <summary>
    /// The invariants of an inward payment that goes back (CH6, test list of R16 to R18), for each that the test used: every
    /// return debit is a debit booking; of those of one inward payment one at most is not refused; and a recall has exactly one
    /// booking and one return debit. That one fits the state of its instruction is with the other invariants of an instruction.
    /// </summary>
    [TearDown]
    public async Task TheInvariantsOfGoingBackHold()
    {
        await using var context = Contexts.Create();
        foreach (var account in _accounts.Distinct())
        {
            foreach (var inward in await InwardInStore(account))
            {
                var references = inward.ReturnDebits.Select(row => row.BookingReference).ToList();
                var bookings = await context.Bookings.AsNoTracking().Where(row => references.Contains(row.BookingReference)).ToListAsync();
                Assert.That(bookings, Has.Count.EqualTo(references.Count), "every return debit has a booking");
                Assert.That(bookings.Select(row => row.Direction), Is.All.EqualTo("debit"));
                Assert.That(inward.ReturnDebits.Count(row => row.State != "refused"), Is.LessThanOrEqualTo(1), "one return debit at most is not refused");
                var ofTheRecall = inward.Bookings.Where(row => row.Direction == "debit").Select(row => row.BookingReference).ToList();
                Assert.That(ofTheRecall, Has.Count.EqualTo(inward.Recall is null ? 0 : 1), "a recall has one booking, and nothing else debits the inward payment itself");
                Assert.That(ofTheRecall, Is.SubsetOf(references), "the booking of a recall is a return debit");
            }
        }

        AssertNobodyIsLogged(Log.Entries.Select(entry => entry.Message));
    }
}
