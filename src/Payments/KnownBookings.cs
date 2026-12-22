using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments;

/// <summary>
/// Reads what is known of a booking from the payments module's store (CH4 R26, CH5 R22, CH6 R29), in one statement and
/// with no lock. It reads the tables whose rows never change, so it waits for nobody who is at work on a payment, and what it says
/// of a booking never changes.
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
                Credit = context.Bookings.Where(credit => credit.InwardPaymentId == booking.InwardPaymentId && credit.Direction == CreditWord).Select(credit => credit.BookingReference).SingleOrDefault(),
                SentBack = context.Instructions.Where(instruction => instruction.PaymentId == booking.PaymentId)
                    .Join(context.Bookings, instruction => instruction.ReturnOfBooking, credit => credit.BookingReference, (_, credit) => credit.InwardPaymentId)
                    .Join(context.InwardPayments, id => id, inward => inward.InwardPaymentId, (_, inward) => inward)
                    .SingleOrDefault(),
                Return = context.Returns.SingleOrDefault(back => back.PaymentId == booking.PaymentId),
                Debit = context.Bookings.Where(debit => debit.PaymentId == booking.PaymentId && debit.Direction == DebitWord).Select(debit => debit.BookingReference).SingleOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var known = rows.ToDictionary(
            row => row.Booking.BookingReference,
            row => (row.Inward, row.SentBack, row.Booking.Direction == DebitWord) switch
            {
                ({ } inward, _, false) => OfInward(inward),
                ({ } inward, _, true) => OfReturnDebit(inward, row.Credit!, endToEndId: null, ReturnReason.Recalled),
                (null, { } inward, _) => OfReturnDebit(inward, row.Instruction!.ReturnOfBooking!, row.Instruction.InstructionId, ReturnReason.SentBackByCustomer),
                (null, null, true) => OfDebit(row.Instruction!),
                (null, null, false) => OfReturn(row.Instruction!, row.Debit!, row.Return!),
            },
            StringComparer.Ordinal);
        return [.. references.Select(reference => known.GetValueOrDefault(reference.Text))];
    }

    private static readonly string CreditWord = StoreWords.Of(Direction.Credit);
    private static readonly string DebitWord = StoreWords.Of(Direction.Debit);

    private static KnownBooking OfInward(InwardPaymentRecord record)
    {
        var payment = record.Content();
        return new KnownBooking(
            payment.Account, Direction.Credit, payment.Amount, EndToEndId: null, new Counterparty(payment.Payer.Name, payment.Payer.Account), payment.Reference, Returns: null, ReturnReason: null);
    }

    /// <summary>A debit that sends an inward payment back: all that is said of its credit, and whose instruction it is, what it returns and why.</summary>
    private static KnownBooking OfReturnDebit(InwardPaymentRecord record, string credit, string? endToEndId, ReturnReason reason) =>
        OfInward(record) with { Direction = Direction.Debit, EndToEndId = endToEndId, Returns = BookingReference.Of(credit), ReturnReason = reason };

    private static KnownBooking OfDebit(PaymentInstructionRecord record)
    {
        var instruction = record.Payment();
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
