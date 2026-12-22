using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>
/// Reads what is known of a booking from the payments module's store (CH4 R26, CH5 R22), in one statement and
/// with no lock. It reads the tables whose rows never change, so it waits for nobody who is at work on a payment.
/// </summary>
public sealed class KnownBookings(ModuleContexts<PaymentsDbContext> contexts) : IKnownBookings
{
    public async Task<IReadOnlyList<KnownBooking?>> Of(IReadOnlyList<BookingReference> references, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(references);
        var texts = references.Select(reference => reference.Text).Distinct().ToList();
        await using var context = contexts.Create();
        var rows = await context.Bookings.AsNoTracking()
            .Where(booking => texts.Contains(booking.BookingReference))
            .Select(booking => new
            {
                Booking = booking,
                Instruction = context.Instructions.SingleOrDefault(instruction => instruction.PaymentId == booking.PaymentId),
                Inward = context.InwardPayments.SingleOrDefault(inward => inward.InwardPaymentId == booking.InwardPaymentId),
                Return = context.Returns.SingleOrDefault(back => back.PaymentId == booking.PaymentId),
                Debit = context.Bookings.Where(debit => debit.PaymentId == booking.PaymentId && debit.Direction == DebitWord).Select(debit => debit.BookingReference).SingleOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var known = rows.ToDictionary(
            row => row.Booking.BookingReference,
            row => row.Inward is { } inward ? OfInward(inward)
                : row.Booking.Direction == DebitWord ? OfDebit(row.Instruction!)
                : OfReturn(row.Instruction!, row.Debit!, row.Return!),
            StringComparer.Ordinal);
        return [.. references.Select(reference => known.GetValueOrDefault(reference.Text))];
    }

    private static readonly string DebitWord = StoreWords.Of(Direction.Debit);

    private static KnownBooking OfInward(InwardPaymentRecord record)
    {
        var payment = record.Content();
        return new KnownBooking(
            payment.Account, Direction.Credit, payment.Amount, EndToEndId: null, new Counterparty(payment.Payer.Name, payment.Payer.Account), payment.Reference, Returns: null, ReturnReason: null);
    }

    private static KnownBooking OfDebit(PaymentInstructionRecord record)
    {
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

    /// <summary>The credit that sends a payment back: all that is said of its debit, and what it returns and why.</summary>
    private static KnownBooking OfReturn(PaymentInstructionRecord record, string debit, OutwardReturnRecord back) =>
        OfDebit(record) with { Direction = Direction.Credit, Returns = BookingReference.Of(debit), ReturnReason = ReturnReason.Of(back.ReturnReason) };
}
