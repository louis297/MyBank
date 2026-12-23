using Microsoft.EntityFrameworkCore;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>A settlement window as an operator reads it (CH5 R21).</summary>
/// <param name="WindowNumber">The window number.</param>
/// <param name="State"><c>requested</c>, <c>settling</c> or <c>settled</c>.</param>
/// <param name="RequestedBy">The operator who asked for it.</param>
/// <param name="RequestedAt">When it was asked for.</param>
/// <param name="CutOffAt">When it was cut off, or null when it has not been.</param>
/// <param name="SettledAt">When it was settled, or null when it has not been.</param>
/// <param name="PaymentsSent">How many instructions it sent.</param>
/// <param name="Bookings">How many clearing bookings its batch has.</param>
/// <param name="BookingsNotBooked">How many of them the backend has not made yet.</param>
/// <param name="BookingsRefused">How many of them the backend refused (CH10 R23).</param>
public sealed record WindowReport(
    int WindowNumber,
    string State,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CutOffAt,
    DateTimeOffset? SettledAt,
    int PaymentsSent,
    int Bookings,
    int BookingsNotBooked,
    int BookingsRefused);

/// <summary>Reads a settlement window (CH5 R21), in one statement and with no lock.</summary>
public sealed class WindowReading(ModuleContexts<PaymentsDbContext> contexts)
{
    /// <summary>The window of the number, or null when no window has it.</summary>
    public async Task<WindowReport?> Read(int windowNumber, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await context.Windows.AsNoTracking()
            .Where(window => window.WindowNumber == windowNumber)
            .Select(window => new WindowReport(
                window.WindowNumber,
                window.State,
                window.RequestedBy,
                window.RequestedAt,
                window.CutOffAt,
                window.SettledAt,
                context.States.Count(state => state.WindowNumber == window.WindowNumber),
                context.ClearingBookings.Count(booking => booking.WindowNumber == window.WindowNumber),
                context.ClearingBookings.Count(booking => booking.WindowNumber == window.WindowNumber && booking.State == StoreWords.Settling),
                context.ClearingBookings.Count(booking => booking.WindowNumber == window.WindowNumber && booking.State == StoreWords.Refused)))
            .SingleOrDefaultAsync(cancellationToken);
    }
}
