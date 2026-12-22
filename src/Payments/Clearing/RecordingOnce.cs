using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>How a request of an operator is recorded once, however often it comes and by however many at once (CH5 R8).</summary>
internal static class RecordingOnce
{
    /// <summary>SQL Server's errors for a row that a unique constraint refuses, and that a unique index does.</summary>
    private const int UniqueConstraintBroken = 2627;
    private const int UniqueIndexBroken = 2601;

    /// <summary>
    /// Runs a use case that reads the record it would write, and then writes it. When a unique key refuses what it wrote,
    /// another request wrote first, and has committed: the use case is run once more, from its read, and finds that record.
    /// </summary>
    public static async Task<UseCaseOutcome<T>> RecordOnce<T>(
        this ModuleContexts<PaymentsDbContext> contexts, Func<PaymentsDbContext, CancellationToken, Task<T>> useCase, CancellationToken cancellationToken)
    {
        try
        {
            return await contexts.Run(useCase, cancellationToken);
        }
        catch (DbUpdateException error) when (LostAKey(error))
        {
            return await contexts.Run(useCase, cancellationToken);
        }
    }

    /// <summary>
    /// As <see cref="RecordOnce{T}"/>, for a use case that writes a return debit (CH6 R14). The debit that kept the first run from
    /// writing may be refused before the second reads, and a third request may then win the key. That one is at work on the
    /// inward payment, so this one is to try again later.
    /// </summary>
    public static async Task<UseCaseOutcome<T>> RecordReturnDebitOnce<T>(
        this ModuleContexts<PaymentsDbContext> contexts, Func<PaymentsDbContext, CancellationToken, Task<T>> useCase, CancellationToken cancellationToken)
    {
        try
        {
            return await contexts.RecordOnce(useCase, cancellationToken);
        }
        catch (DbUpdateException error) when (LostAKey(error))
        {
            return new UseCaseOutcome<T>.TryAgainLater();
        }
    }

    private static bool LostAKey(DbUpdateException error) => error.InnerException is SqlException { Number: UniqueConstraintBroken or UniqueIndexBroken };

    /// <summary>Adds the booking of a credit of clearing, and that it waits for a settlement window (R10, R12).</summary>
    public static void AddWaitingCredit(this PaymentsDbContext context, BookingRecord booking)
    {
        context.Bookings.Add(booking);
        context.ClearingBookings.Add(new ClearingBookingRecord { BookingReference = booking.BookingReference, State = StoreWords.Waiting, Since = booking.RecordedAt });
    }
}
