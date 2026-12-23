using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;

namespace MyBank.Payments.Clearing;

/// <summary>
/// The debits that would send an inward payment back (CH6 R14): that of a return instruction, and that of a recall. Of those of
/// one inward payment one at most is asked for or was made, which the database keeps.
/// </summary>
public static class ReturnDebits
{
    /// <summary>Adds the booking of a debit that would send an inward payment back, and that it is asked for (CH6 R14).</summary>
    public static void AddReturnDebit(this PaymentsDbContext context, BookingRecord booking, string inwardPaymentId)
    {
        context.Bookings.Add(booking);
        context.ReturnDebits.Add(new ReturnDebitRecord
        {
            BookingReference = booking.BookingReference,
            InwardPaymentId = inwardPaymentId,
            State = StoreWords.Asking,
            Since = booking.RecordedAt,
        });
    }

    /// <summary>
    /// The state of the return debit of an inward payment that is asked for or was made, or null when there is none: one at most
    /// is not refused (CH6 R14).
    /// </summary>
    public static Task<string?> StateOfReturnDebit(this PaymentsDbContext context, string inwardPaymentId, CancellationToken cancellationToken) =>
        context.ReturnDebits.AsNoTracking()
            .Where(row => row.InwardPaymentId == inwardPaymentId && (row.State == StoreWords.Asking || row.State == StoreWords.Booked))
            .Select(row => row.State)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Moves a return debit from asking to what the backend made of it, in the transaction of the caller: refused, with the reason
    /// (CH10 R11), or booked when there is none. One statement names the state that it changes from (CH11 R15). False when the return
    /// debit is no longer asking, so that another has ended it: nothing is changed then, and the caller writes nothing.
    /// </summary>
    public static async Task<bool> EndReturnDebit(
        this PaymentsDbContext context, string bookingReference, RefusalReason? refusal, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (from, to) = StoreWords.Step(ReturnDebitState.Asking, refusal is null ? ReturnDebitState.Booked : ReturnDebitState.Refused);
        var word = refusal is { } reason ? StoreWords.Of(reason) : null;
        return await context.ReturnDebits
            .Where(row => row.BookingReference == bookingReference && row.State == from)
            .ExecuteUpdateAsync(
                set => set.SetProperty(row => row.State, to).SetProperty(row => row.Since, now).SetProperty(row => row.RefusalReason, word),
                cancellationToken) == 1;
    }

    /// <summary>Logs that a return debit had ended by another hand when its end was to be written (CH11 R15). The locks should keep that from happening.</summary>
    internal static void LogEndedByAnother(this ILogger logger, string bookingReference) => logger.LogError(
        "The return debit {BookingReference} was no longer asked for when the answer of the backend was to be written: another has ended it. Nothing was written.",
        bookingReference);

    /// <summary>The inward payment that a return debit would send back.</summary>
    public static Task<InwardPaymentRecord> InwardPaymentOfReturnDebit(this PaymentsDbContext context, string bookingReference, CancellationToken cancellationToken) =>
        context.ReturnDebits.AsNoTracking()
            .Where(debit => debit.BookingReference == bookingReference)
            .Join(context.InwardPayments, debit => debit.InwardPaymentId, inward => inward.InwardPaymentId, (_, inward) => inward)
            .SingleAsync(cancellationToken);
}
