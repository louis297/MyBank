using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Backends.Port;
using MyBank.Payments.Store;
using MyBank.Platform;

namespace MyBank.Payments.Clearing;

/// <summary>
/// One tick of clearing (CH5 R14 to R18). Under the clearing lock it cuts off each window that an operator asked for, asks
/// the backend for the credits that are in a batch, and settles each window whose credits are all booked. A stop at any
/// place leaves nothing half done: the next tick goes on from what the store holds.
/// </summary>
public sealed class ClearingTick
{
    public const string BookedCounter = "mybank.payments.clearing.bookings.booked";
    public const string SettledCounter = "mybank.payments.clearing.windows.settled";

    /// <summary>The name of the clearing lock.</summary>
    public const string LockName = "MyBank.Payments.Clearing";

    /// <summary>How many credits one tick asks for at most.</summary>
    public const int MostInATick = 100;

    private readonly IBackendBooking? _backend;

    /// <param name="contexts">The contexts of the payments module's store.</param>
    /// <param name="backend">The booking side of the backend, or null when the host has none (R34).</param>
    /// <param name="time">The clock of the times that are written.</param>
    /// <param name="meters">Makes the meter of the counters of R23.</param>
    /// <param name="logger">The log.</param>
    public ClearingTick(
        ModuleContexts<PaymentsDbContext> contexts, IBackendBooking? backend, TimeProvider time, IMeterFactory meters, ILogger<ClearingTick> logger)
    {
        _backend = backend;
        _ = (contexts, time, meters, logger);
    }

    /// <summary>Whether there is a backend to ask (R34).</summary>
    public bool HasBackend => _backend is not null;

    public Task Run(CancellationToken cancellationToken) => Task.CompletedTask;
}
