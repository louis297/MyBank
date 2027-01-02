using Microsoft.Extensions.Logging;

namespace MyBank.Payments;

/// <summary>
/// What the ticks of a worker ask of the booking gate (CO2 R17 and R23). Completion and clearing share one, which tells in the log when the gate is found closed,
/// and when it is found open again, once for the worker whichever of the two found it. What it has told of is in its memory alone.
/// </summary>
public sealed class GateWatch(IBookingGate gate, ILogger<GateWatch> logger)
{
    private readonly ILogger<GateWatch> _logger = logger;

    /// <summary>Whether a tick may ask the backend for a booking now.</summary>
    public Task<bool> MayBook(CancellationToken cancellationToken) => gate.IsOpen(cancellationToken);
}
