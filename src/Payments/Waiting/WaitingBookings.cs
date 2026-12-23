using MyBank.Payments.Store;

namespace MyBank.Payments.Waiting;

/// <summary>One piece of waiting work: its kind, the booking that is waited for, and since when it waits.</summary>
internal sealed class WaitingBooking
{
    public required string Kind { get; init; }

    public required string BookingReference { get; init; }

    public required DateTimeOffset Since { get; init; }
}

/// <summary>What waiting work is (CH7 R30), said once, for the health check and for the read of an operator (CH10 R20).</summary>
internal static class WaitingBookings
{
    /// <summary>An instruction, of either kind, that has been received and has no answer. It waits for its debit.</summary>
    public const string Instruction = "instruction";

    /// <summary>A recall whose return debit the backend has not answered for.</summary>
    public const string Recall = "recall";

    /// <summary>A clearing booking that is settling.</summary>
    public const string ClearingBooking = "clearingBooking";

    private static readonly string Debit = StoreWords.Of(Backends.Port.Domain.Direction.Debit);

    /// <summary>Every piece of waiting work of the store, for a statement that goes on from it.</summary>
    public static IQueryable<WaitingBooking> Waiting(this PaymentsDbContext store)
    {
        var instructions = store.States
            .Where(state => state.State == StoreWords.Received)
            .Join(
                store.Bookings.Where(booking => booking.Direction == Debit),
                state => state.PaymentId,
                booking => booking.PaymentId,
                (state, booking) => new WaitingBooking { Kind = Instruction, BookingReference = booking.BookingReference, Since = state.Since });

        // The debit of a recall is a booking of the inward payment itself. That of a return instruction is counted with its instruction.
        var recalls = store.ReturnDebits
            .Where(debit => debit.State == StoreWords.Asking
                && store.Bookings.Any(booking => booking.BookingReference == debit.BookingReference && booking.InwardPaymentId != null))
            .Select(debit => new WaitingBooking { Kind = Recall, BookingReference = debit.BookingReference, Since = debit.Since });
        var clearing = store.ClearingBookings
            .Where(row => row.State == StoreWords.Settling)
            .Select(row => new WaitingBooking { Kind = ClearingBooking, BookingReference = row.BookingReference, Since = row.Since });
        return instructions.Concat(recalls).Concat(clearing);
    }
}
