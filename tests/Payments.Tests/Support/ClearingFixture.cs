using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Clearing;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;

namespace MyBank.Payments.Tests.Support;

/// <summary>What the store holds of one inward payment.</summary>
public sealed record KeptInward(InwardPaymentRecord Record, IReadOnlyList<BookingRecord> Bookings, IReadOnlyList<ClearingBookingRecord> Clearing);

/// <summary>What every test of simulated clearing has, beside what a test of the use cases of CH4 has.</summary>
public abstract class ClearingFixture : PaymentsFixture
{
    /// <summary>The operator of every request of these tests.</summary>
    protected const string Operator = "ana";

    /// <summary>A request id drawn for the test.</summary>
    protected static RequestId NewRequest() => RequestId.Of("req-" + RandomNumberGenerator.GetHexString(16, lowercase: true));

    /// <summary>The inward payment: 250.00 NZD for an account that no other test uses.</summary>
    protected static InwardPayment Inward(AccountNumber? account = null) =>
        new(account ?? Account(), Nzd(250m), new Payer("Aroha Ngāta", "12-3456-0123456-000"), "INV 20417");

    protected Task<InjectOutcome> Inject(RequestId request, InwardPayment payment) =>
        new InwardPaymentInjecting(Contexts, Time, Logger<InwardPaymentInjecting>()).Inject(request, payment, Operator, CancellationToken.None);

    protected Task<RequestWindowOutcome> AskForWindow(RequestId request) =>
        new WindowRequesting(Contexts, Time, Logger<WindowRequesting>()).Request(request, Operator, CancellationToken.None);

    /// <summary>Asks for a window under a request id of its own. Gives back its number.</summary>
    protected async Task<int> AskForWindow() => ((RequestWindowOutcome.Recorded)await AskForWindow(NewRequest())).WindowNumber;

    protected Task<WindowReport?> Read(int windowNumber) => new WindowReading(Contexts).Read(windowNumber, CancellationToken.None);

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
            kept.Add(new KeptInward(record, bookings, await context.ClearingBookings.AsNoTracking().Where(row => references.Contains(row.BookingReference)).ToListAsync()));
        }

        return kept;
    }

    /// <summary>No log entry holds a payer's name, a payer's account or a reference (R23), and none a payee's (CH4 R25).</summary>
    protected void AssertNobodyIsLogged(IEnumerable<string> messages) => Assert.That(
        messages,
        Has.None.Contains("Aroha").And.None.Contains("0123456-000").And.None.Contains("INV 20417")
            .And.None.Contains("Harbour").And.None.Contains("0987654").And.None.Contains("Order 88"));
}
