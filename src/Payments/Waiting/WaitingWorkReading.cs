using Microsoft.EntityFrameworkCore;
using MyBank.Payments.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Payments.Waiting;

/// <summary>What the backend last said of a booking that it has not made (CH10 R16).</summary>
/// <param name="Times">How often it has said "try again later".</param>
/// <param name="LastAt">When it last did.</param>
/// <param name="LastReason">What it said then, in the words of the port.</param>
public sealed record Asked(int Times, DateTimeOffset LastAt, string LastReason);

/// <summary>One piece of waiting work, of the three kinds of CH7 R30, as an operator reads it (CH10 R20).</summary>
/// <param name="AccountNumber">The account of the booking that is waited for.</param>
/// <param name="Amount">The amount of that booking.</param>
/// <param name="Since">Since when it waits.</param>
/// <param name="Asked">What the backend last said of that booking, or null when it has not said "try again later".</param>
public abstract record WaitingItem(string AccountNumber, Money Amount, DateTimeOffset Since, Asked? Asked)
{
    /// <summary>An instruction, of either kind, that has no answer.</summary>
    public sealed record Instruction(
        string PaymentId, string CorporateCustomerId, string InstructionId, bool IsReturn, string AccountNumber, Money Amount, DateTimeOffset Since, Asked? Asked)
        : WaitingItem(AccountNumber, Amount, Since, Asked);

    /// <summary>A recall that has no outcome.</summary>
    public sealed record Recall(string InwardPaymentId, string AccountNumber, Money Amount, DateTimeOffset Since, Asked? Asked)
        : WaitingItem(AccountNumber, Amount, Since, Asked);

    /// <summary>A clearing booking that is settling: the credit of an inward payment, or of an outward payment that comes back, by the id of either.</summary>
    public sealed record ClearingBooking(bool IsReturn, string ParentId, int WindowNumber, string AccountNumber, Money Amount, DateTimeOffset Since, Asked? Asked)
        : WaitingItem(AccountNumber, Amount, Since, Asked);
}

/// <summary>The waiting work as an operator reads it (CH10 R20).</summary>
/// <param name="Instructions">How many instructions wait.</param>
/// <param name="Recalls">How many recalls wait.</param>
/// <param name="ClearingBookings">How many clearing bookings wait.</param>
/// <param name="Longest">Those that have waited longest, the longest first.</param>
public sealed record WaitingWork(int Instructions, int Recalls, int ClearingBookings, IReadOnlyList<WaitingItem> Longest);

/// <summary>Reads the waiting work (CH10 R20), in one statement and with no lock. It asks no backend and changes nothing.</summary>
public sealed class WaitingWorkReading(ModuleContexts<PaymentsDbContext> contexts)
{
    /// <summary>How many pieces of waiting work are given at most.</summary>
    public const int Most = 100;

    public async Task<WaitingWork> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        var waiting = context.Waiting();

        // Each row has the three numbers, so that they are of the moment of the list. With no row, each is zero.
        var rows = await waiting
            .OrderBy(work => work.Since).ThenBy(work => work.BookingReference)
            .Take(Most)
            .Join(context.Bookings, work => work.BookingReference, booking => booking.BookingReference, (work, booking) => new
            {
                work,
                booking.InwardPaymentId,
                Instruction = context.Instructions.SingleOrDefault(instruction => instruction.PaymentId == booking.PaymentId),

                // The inward payment that the booking is for, or that a return instruction would send back.
                Inward = context.InwardPayments.SingleOrDefault(inward => inward.InwardPaymentId == (booking.InwardPaymentId
                    ?? context.ReturnDebits.Where(debit => debit.BookingReference == booking.BookingReference).Select(debit => debit.InwardPaymentId).SingleOrDefault())),
                WindowNumber = context.ClearingBookings.Where(row => row.BookingReference == booking.BookingReference).Select(row => row.WindowNumber).SingleOrDefault(),
                Said = context.BookingWaits.SingleOrDefault(row => row.BookingReference == booking.BookingReference),
                Instructions = waiting.Count(other => other.Kind == WaitingBookings.Instruction),
                Recalls = waiting.Count(other => other.Kind == WaitingBookings.Recall),
                ClearingBookings = waiting.Count(other => other.Kind == WaitingBookings.ClearingBooking),
            })
            .OrderBy(row => row.work.Since).ThenBy(row => row.work.BookingReference)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return rows.Count == 0
            ? new WaitingWork(0, 0, 0, [])
            : new WaitingWork(rows[0].Instructions, rows[0].Recalls, rows[0].ClearingBookings, [.. rows.Select(row =>
                ItemOf(row.work, row.Instruction, row.Inward, isOfInwardPayment: row.InwardPaymentId is not null, row.WindowNumber, row.Said))]);
    }

    private static WaitingItem ItemOf(
        WaitingBooking work, PaymentInstructionRecord? instruction, InwardPaymentRecord? inward, bool isOfInwardPayment, int? windowNumber, BookingWaitRecord? said)
    {
        // A payment instruction has an amount of its own. A return instruction has that of the inward payment (CH6 R16).
        var account = instruction?.AccountNumber ?? inward!.AccountNumber;
        var amount = instruction?.Amount ?? inward!.Amount;
        var asked = said is null ? null : new Asked(said.Times, said.LastAt, said.LastReason);
        return work.Kind switch
        {
            WaitingBookings.Instruction => new WaitingItem.Instruction(
                instruction!.PaymentId, instruction.CorporateCustomerId, instruction.InstructionId, instruction.ReturnOf is not null, account, amount, work.Since, asked),
            WaitingBookings.Recall => new WaitingItem.Recall(inward!.InwardPaymentId, account, amount, work.Since, asked),
            _ => new WaitingItem.ClearingBooking(
                !isOfInwardPayment, isOfInwardPayment ? inward!.InwardPaymentId : instruction!.PaymentId, windowNumber!.Value, account, amount, work.Since, asked),
        };
    }
}
