using Microsoft.Extensions.Logging;

namespace MyBank.Payments;

/// <summary>
/// What the ticks of a worker ask of the booking gate (CO2 R17 and R23). Completion and clearing share one, which tells in the log when the gate is found closed,
/// and when it is found open again, once for the worker whichever of the two found it. What it has told of is in its memory alone.
/// </summary>
public sealed class GateWatch(IBookingGate gate, ILogger<GateWatch> logger)
{
    /// <summary>1 while the worker has told that the gate is closed, and 0 before, and once it has told that it is open again.</summary>
    private int _toldClosed;

    /// <summary>Whether a tick may ask the backend for a booking now.</summary>
    public async Task<bool> MayBook(CancellationToken cancellationToken)
    {
        var open = await gate.IsOpen(cancellationToken);

        // The two ask at the same time: the one that changes what was told is the one that tells.
        if (open && Interlocked.Exchange(ref _toldClosed, 0) == 1)
        {
            logger.LogInformation("The bank may ask its backend for bookings again: completion and clearing go on.");
        }
        else if (!open && Interlocked.Exchange(ref _toldClosed, 1) == 0)
        {
            logger.LogWarning("The bank may not ask its backend for a booking now: completion and clearing do nothing until it may.");
        }

        return open;
    }
}
