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
public sealed record WindowReport(
    int WindowNumber,
    string State,
    string RequestedBy,
    DateTimeOffset RequestedAt,
    DateTimeOffset? CutOffAt,
    DateTimeOffset? SettledAt,
    int PaymentsSent,
    int Bookings,
    int BookingsNotBooked);

/// <summary>Reads a settlement window (CH5 R21), in one statement and with no lock.</summary>
public sealed class WindowReading(ModuleContexts<PaymentsDbContext> contexts)
{
    /// <summary>The window of the number, or null when no window has it.</summary>
    public Task<WindowReport?> Read(int windowNumber, CancellationToken cancellationToken)
    {
        _ = contexts;
        throw new NotImplementedException();
    }
}
