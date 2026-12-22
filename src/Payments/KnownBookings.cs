using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>
/// Reads what is known of a booking from the payments module's store (CH4 R26), in one statement and with no lock. It
/// reads the two tables that never change, so it waits for nobody who is at work on an instruction.
/// </summary>
public sealed class KnownBookings(ModuleContexts<PaymentsDbContext> contexts) : IKnownBookings
{
    public async Task<IReadOnlyList<KnownBooking?>> Of(IReadOnlyList<BookingReference> references, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(references);
        var texts = references.Select(reference => reference.Text).Distinct().ToList();
        await using var context = contexts.Create();
        var known = await context.Bookings.AsNoTracking()
            .Where(booking => texts.Contains(booking.BookingReference) && booking.Direction == "debit")
            .Join(context.Instructions.AsNoTracking(), booking => booking.PaymentId, instruction => instruction.PaymentId, (booking, instruction) => new { booking, instruction })
            .ToDictionaryAsync(row => row.booking.BookingReference, row => Known(row.booking, row.instruction), StringComparer.Ordinal, cancellationToken);
        return [.. references.Select(reference => known.GetValueOrDefault(reference.Text))];
    }

    private static KnownBooking Known(BookingRecord booking, PaymentInstructionRecord record)
    {
        // CH4 records debits alone. The counterparty of a credit is the payer, which CH5 brings.
        if (StoreWords.DirectionOf(booking.Direction) != Direction.Debit)
        {
            throw new InvalidOperationException($"The booking of the payment {booking.PaymentId} is a credit, and nothing is known of whom it is from.");
        }

        var instruction = record.Content();
        return new KnownBooking(
            instruction.Account,
            Direction.Debit,
            instruction.Amount,
            instruction.InstructionId,
            new Counterparty(instruction.Payee.Name, instruction.Payee.Account),
            instruction.Reference,
            Returns: null,
            ReturnReason: null);
    }
}
