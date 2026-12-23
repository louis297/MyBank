using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Waiting;

/// <summary>
/// The health check payments:waiting (CH7 R30 to R32): healthy when no waiting work waits longer than the limit, degraded
/// when some does, and unhealthy when the store did not answer within 5 seconds. It says how much of each kind waits too
/// long, and since when the oldest does, and names no payment, no account and no corporate customer: /health asks for no
/// credential. It ends nothing (R33).
/// </summary>
public sealed class WaitingHealthCheck(ModuleContexts<PaymentsDbContext> contexts, WaitingSettings settings, TimeProvider time) : IHealthCheck
{
    public const string Name = "payments:waiting";

    /// <summary>How many instructions, of either kind, have been received for too long and have no answer.</summary>
    public const string InstructionsField = "instructions";

    /// <summary>How many recalls the backend has not answered for too long.</summary>
    public const string RecallsField = "recalls";

    /// <summary>How many clearing bookings have been settling for too long.</summary>
    public const string ClearingBookingsField = "clearingBookings";

    /// <summary>Since when the oldest of them waits. Left out when nothing waits too long.</summary>
    public const string WaitingSinceField = "waitingSinceDateTime";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var before = time.GetUtcNow() - settings.Limit;
        await using var store = contexts.Create();
        var instructions = store.States
            .Where(row => row.State == StoreWords.Received && row.Since < before)
            .Select(row => new { Kind = InstructionsField, row.Since });

        // The debit of a recall is a booking of the inward payment itself. That of a return instruction is counted with its instruction.
        var recalls = store.ReturnDebits
            .Where(debit => debit.State == StoreWords.Asking && debit.Since < before
                && store.Bookings.Any(booking => booking.BookingReference == debit.BookingReference && booking.InwardPaymentId != null))
            .Select(debit => new { Kind = RecallsField, debit.Since });
        var clearing = store.ClearingBookings
            .Where(row => row.State == StoreWords.Settling && row.Since < before)
            .Select(row => new { Kind = ClearingBookingsField, row.Since });

        // One statement, so that the three numbers are of one moment.
        var waiting = await instructions.Concat(recalls).Concat(clearing)
            .GroupBy(work => work.Kind)
            .Select(kind => new { kind.Key, Count = kind.Count(), Since = kind.Min(work => work.Since) })
            .ToListAsync(cancellationToken);

        int Count(string kind) => waiting.SingleOrDefault(work => work.Key == kind)?.Count ?? 0;
        var data = new Dictionary<string, object>
        {
            [InstructionsField] = Count(InstructionsField),
            [RecallsField] = Count(RecallsField),
            [ClearingBookingsField] = Count(ClearingBookingsField),
        };
        if (waiting.Count == 0)
        {
            return HealthCheckResult.Healthy(data: data);
        }

        data[WaitingSinceField] = InstantText.Of(waiting.Min(work => work.Since));
        return HealthCheckResult.Degraded("Work waits too long for the backend.", data: data);
    }
}
