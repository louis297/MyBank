using Microsoft.EntityFrameworkCore;
using MyBank.Backends.Port.Domain;
using MyBank.Payments.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Clearing;

/// <summary>The credit of an inward payment, as an operator reads it.</summary>
/// <param name="State"><c>waiting</c>, <c>settling</c>, <c>booked</c> or <c>refused</c>.</param>
/// <param name="WindowNumber">The window that took it, from <c>settling</c> on.</param>
/// <param name="Since">Since when it is in that state.</param>
/// <param name="Reason">Why the backend refused it, in the port's words, when it is <c>refused</c>.</param>
public sealed record InwardCredit(string State, int? WindowNumber, DateTimeOffset Since, string? Reason);

/// <summary>A debit that would send an inward payment back, or did, as an operator reads it.</summary>
/// <param name="PaymentId">The payment id of the return instruction that asked for it, or null for a recall.</param>
/// <param name="RecalledBy">The operator who recalled the inward payment, or null for a return instruction.</param>
/// <param name="RecalledAt">When that was, or null for a return instruction.</param>
/// <param name="State"><c>asking</c>, <c>booked</c> or <c>refused</c>.</param>
/// <param name="Since">Since when it is in that state.</param>
/// <param name="Reason">Why the backend refused it, in the port's words, when it is <c>refused</c>.</param>
public sealed record InwardReturnDebit(string? PaymentId, string? RecalledBy, DateTimeOffset? RecalledAt, string State, DateTimeOffset Since, string? Reason);

/// <summary>An inward payment as an operator reads it (CH10 R22): no payer, no reference and no booking reference.</summary>
/// <param name="InwardPaymentId">The inward payment id.</param>
/// <param name="AccountNumber">The account that the money was sent to.</param>
/// <param name="Amount">The amount.</param>
/// <param name="InjectedBy">The operator who injected it.</param>
/// <param name="InjectedAt">When that was.</param>
/// <param name="Credit">What became of its credit.</param>
/// <param name="ReturnDebits">Each debit that would send it back, the oldest first.</param>
public sealed record InwardPaymentReport(
    string InwardPaymentId,
    string AccountNumber,
    Money Amount,
    string InjectedBy,
    DateTimeOffset InjectedAt,
    InwardCredit Credit,
    IReadOnlyList<InwardReturnDebit> ReturnDebits);

/// <summary>Reads one inward payment and what became of it (CH10 R22), in one statement and with no lock. It asks no backend and changes nothing.</summary>
public sealed class InwardPaymentReading(ModuleContexts<PaymentsDbContext> contexts)
{
    private static readonly string Credit = StoreWords.Of(Direction.Credit);

    /// <summary>The inward payment of the id, or null when no inward payment has it.</summary>
    public async Task<InwardPaymentReport?> Read(string inwardPaymentId, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var there = await context.InwardPayments
            .Where(inward => inward.InwardPaymentId == inwardPaymentId)
            .Select(inward => new
            {
                inward,
                Credit = context.Bookings
                    .Where(booking => booking.InwardPaymentId == inwardPaymentId && booking.Direction == Credit)
                    .Join(context.ClearingBookings, booking => booking.BookingReference, clearing => clearing.BookingReference, (_, clearing) => clearing)
                    .Single(),
                Recall = context.Recalls.SingleOrDefault(recall => recall.InwardPaymentId == inwardPaymentId),
                Debits = context.ReturnDebits
                    .Where(debit => debit.InwardPaymentId == inwardPaymentId)
                    .Join(context.Bookings, debit => debit.BookingReference, booking => booking.BookingReference, (debit, booking) => new { debit, booking })
                    .OrderBy(of => of.booking.RecordedAt).ThenBy(of => of.booking.BookingReference)
                    .ToList(),
            })
            .AsNoTracking()
            .AsSingleQuery()
            .SingleOrDefaultAsync(cancellationToken);
        if (there is null)
        {
            return null;
        }

        return new InwardPaymentReport(
            there.inward.InwardPaymentId,
            there.inward.AccountNumber,
            there.inward.Amount,
            there.inward.InjectedBy,
            there.inward.InjectedAt,
            new InwardCredit(there.Credit.State, there.Credit.WindowNumber, there.Credit.Since, there.Credit.RefusalReason),
            [.. there.Debits.Select(of => DebitOf(of.debit, of.booking, there.Recall))]);
    }

    /// <summary>A return debit. That of a recall is a booking of the inward payment itself, and any other is one of a return instruction.</summary>
    private static InwardReturnDebit DebitOf(ReturnDebitRecord debit, BookingRecord booking, RecallRecord? recall)
    {
        var by = booking.InwardPaymentId is null ? null : recall;

        // A row that was refused before there were reasons was refused for lack of money (CH10 R11).
        var reason = debit.State == StoreWords.Refused ? debit.RefusalReason ?? StoreWords.Of(RefusalReason.InsufficientFunds) : null;
        return new InwardReturnDebit(booking.PaymentId, by?.RequestedBy, by?.RequestedAt, debit.State, debit.Since, reason);
    }
}
