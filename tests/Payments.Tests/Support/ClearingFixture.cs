using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;

namespace MyBank.Payments.Tests.Support;

/// <summary>What the store holds of one inward payment.</summary>
public sealed record KeptInward(
    InwardPaymentRecord Record, IReadOnlyList<BookingRecord> Bookings, IReadOnlyList<ClearingBookingRecord> Clearing, RecallRecord? Recall, IReadOnlyList<ReturnDebitRecord> ReturnDebits);

/// <summary>What every test of simulated clearing has, beside what a test of the use cases of CH4 has.</summary>
public abstract class ClearingFixture : PaymentsFixture
{
    /// <summary>The operator of every request of these tests.</summary>
    protected const string Operator = "ana";

    private readonly List<PaymentsHost> _hosts = [];

    /// <summary>A request id drawn for the test.</summary>
    protected static RequestId NewRequest() => RequestId.Of("req-" + RandomNumberGenerator.GetHexString(16, lowercase: true));

    /// <summary>The inward payment: 250.00 NZD for an account that no other test uses.</summary>
    protected static InwardPayment Inward(AccountNumber? account = null) =>
        new(account ?? Account(), Nzd(250m), new Payer("Aroha Ngāta", "12-3456-0123456-000"), "INV 20417");

    protected Task<InjectOutcome> Inject(RequestId request, InwardPayment payment) =>
        new InwardPaymentInjecting(Contexts, Time, Logger<InwardPaymentInjecting>()).Inject(request, payment, Operator, CancellationToken.None);

    protected Task<ReturnOutcome> Return(RequestId request, string paymentId, string reason = "AC04") =>
        new ReturnRecording(Contexts, Time, Logger<ReturnRecording>()).Record(request, paymentId, ReturnReason.Of(reason), Operator, CancellationToken.None);

    protected Task<RequestWindowOutcome> AskForWindow(RequestId request) =>
        new WindowRequesting(Contexts, Time, Logger<WindowRequesting>()).Request(request, Operator, CancellationToken.None);

    /// <summary>Asks for a window under a request id of its own. Gives back its number.</summary>
    protected async Task<int> AskForWindow() => ((RequestWindowOutcome.Recorded)await AskForWindow(NewRequest())).WindowNumber;

    protected Task<WindowReport?> Read(int windowNumber) => new WindowReading(Contexts).Read(windowNumber, CancellationToken.None);

    /// <summary>What the payments module says of each booking reference (CH5 R22).</summary>
    protected Task<IReadOnlyList<KnownBooking?>> Known(params BookingReference[] references) => new KnownBookings(Contexts).Of(references, CancellationToken.None);

    /// <summary>What the store holds for an account of inward payments, in the order of their ids.</summary>
    protected async Task<IReadOnlyList<KeptInward>> InwardInStore(AccountNumber account)
    {
        await using var context = Contexts.Create();
        var records = await context.InwardPayments.AsNoTracking().Where(row => row.AccountNumber == account.Text).OrderBy(row => row.InwardPaymentId).ToListAsync();
        var kept = new List<KeptInward>();
        foreach (var record in records)
        {
            var bookings = await context.Bookings.AsNoTracking().Where(row => row.InwardPaymentId == record.InwardPaymentId).ToListAsync();
            var references = bookings.Select(row => row.BookingReference).ToList();
            kept.Add(new KeptInward(
                record,
                bookings,
                await context.ClearingBookings.AsNoTracking().Where(row => references.Contains(row.BookingReference)).ToListAsync(),
                await context.Recalls.AsNoTracking().SingleOrDefaultAsync(row => row.InwardPaymentId == record.InwardPaymentId),
                await context.ReturnDebits.AsNoTracking().Where(row => row.InwardPaymentId == record.InwardPaymentId).ToListAsync()));
        }

        return kept;
    }

    // ---- Clearing ----

    /// <summary>Clearing in a small host, whose first tick has ended.</summary>
    protected async Task<PaymentsHost> StartClearing(IBackendBooking? backend = null)
    {
        var host = await PaymentsHost.StartClearing(Store, backend ?? Backend, Time, gate: Gate);
        _hosts.Add(host);
        await host.WaitForTicks(1);
        return host;
    }

    /// <summary>Moves the time on by the interval, and waits until the tick that comes has ended.</summary>
    protected async Task Tick(PaymentsHost host, int times = 1)
    {
        for (var tick = 0; tick < times; tick++)
        {
            var next = host.Ticks + 1;
            Time.Advance(ClearingSettings.Default.Interval);
            await host.WaitForTicks(next);
        }
    }

    /// <summary>One tick of clearing with no host, for a test that has its own way to repeat it or to end it.</summary>
    protected ClearingTick OneTick(IBackendBooking? backend = null) => new(Contexts, backend ?? Backend, new GateWatch(Gate, Logger<GateWatch>()), Time, Meter.Factory, Logger<ClearingTick>());

    /// <summary>The credits that the backend was asked for, in order.</summary>
    protected IReadOnlyList<BookingRequest> CreditsAsked => [.. Backend.Asked.Where(asked => asked.Direction == Direction.Credit)];

    /// <summary>An instruction that a window has sent: its payment id, the window, and the host, which goes on.</summary>
    protected async Task<(string PaymentId, int Window, PaymentsHost Host)> Sent()
    {
        await Take(Instruction());
        var number = await AskForWindow();
        var host = await StartClearing();
        var kept = await TheOne();
        Assert.That(kept.States.Single().State, Is.EqualTo("sent"));
        return (kept.Record.PaymentId, number, host);
    }

    /// <summary>The credit that sends the one instruction back, and its clearing booking.</summary>
    protected async Task<(BookingRecord Booking, ClearingBookingRecord Clearing)> Credit()
    {
        var booking = (await TheOne()).Bookings.Single(row => row.Direction == "credit");
        await using var context = Contexts.Create();
        return (booking, await context.ClearingBookings.AsNoTracking().SingleAsync(row => row.BookingReference == booking.BookingReference));
    }

    /// <summary>The state of the one clearing booking of an inward payment, and its window.</summary>
    protected async Task<(string State, int? Window)> ClearingOf(InwardPayment payment)
    {
        var row = (await InwardInStore(payment.Account)).Single().Clearing.Single();
        return (row.State, row.WindowNumber);
    }

    /// <summary>
    /// The invariants of simulated clearing (CH5, test list of R13 to R18), over the whole store of a test that has a
    /// database to itself. And whatever the test did, nobody's name, account or reference is in the log of a host.
    /// </summary>
    [TearDown]
    public async Task TheInvariantsOfClearingHold()
    {
        foreach (var host in _hosts)
        {
            await host.DisposeAsync();
            AssertNobodyIsLogged(host.Logs.Entries.Select(entry => entry.Message));
        }

        if (!OnAFreshDatabase)
        {
            return;
        }

        await using var context = Contexts.Create();
        var bookings = await context.Bookings.AsNoTracking().ToListAsync();
        var clearing = await context.ClearingBookings.AsNoTracking().ToListAsync();
        var windows = await context.Windows.AsNoTracking().ToListAsync();
        var states = await context.States.AsNoTracking().ToListAsync();
        var answers = await context.Answers.AsNoTracking().ToListAsync();
        Assert.That(clearing.Select(row => row.BookingReference), Is.SubsetOf(bookings.Select(row => row.BookingReference)), "every clearing booking has a booking");
        Assert.That(bookings.Select(row => (row.PaymentId is null) != (row.InwardPaymentId is null)), Is.All.True, "every booking has exactly one parent");
        var creditsBooked = clearing.Where(row => row.State == "booked")
            .Join(bookings, row => row.BookingReference, booking => booking.BookingReference, (_, booking) => booking.PaymentId).OfType<string>();
        Assert.That(states.Where(row => row.State == "returned").Select(row => row.PaymentId), Is.EquivalentTo(creditsBooked), "returned exactly when the credit is booked");
        Assert.That(
            states.Where(row => row.State is "sent" or "returned").Select(row => row.PaymentId),
            Is.SubsetOf(answers.Where(row => row.Answer == "accepted").Select(row => row.PaymentId)),
            "what was sent was accepted");
        Assert.That(
            windows.Where(window => window.State == "settled").Select(window => window.WindowNumber)
                .Intersect(clearing.Where(row => row.State == "settling").Select(row => row.WindowNumber!.Value)),
            Is.Empty,
            "a settled window has every credit booked");
        Assert.That(bookings.Select(row => row.BookingReference), Is.Unique);
        Assert.That(Backend.Held.Select(held => held.Reference), Is.Unique);
    }

    /// <summary>No log entry holds a payer's name, a payer's account or a reference (R23), and none a payee's (CH4 R25).</summary>
    protected void AssertNobodyIsLogged(IEnumerable<string> messages) => Assert.That(
        messages,
        Has.None.Contains("Aroha").And.None.Contains("0123456-000").And.None.Contains("INV 20417")
            .And.None.Contains("Harbour").And.None.Contains("0987654").And.None.Contains("Order 88"));
}
