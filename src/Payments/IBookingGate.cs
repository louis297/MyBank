namespace MyBank.Payments;

/// <summary>
/// The booking gate (CO2 R17): whether the bank may ask its backend for a booking now. The payments module asks it before it records an instruction or a recall,
/// and at the start of each tick of completion and of clearing. Whoever composes the module says what it is: the module itself knows no reason for it to be closed.
/// </summary>
public interface IBookingGate
{
    /// <summary>Whether the gate is open now. An exception that leaves this call is a fault, and no answer.</summary>
    Task<bool> IsOpen(CancellationToken cancellationToken);
}

/// <summary>The gate of a host that composes no other: it is always open.</summary>
internal sealed class OpenGate : IBookingGate
{
    public Task<bool> IsOpen(CancellationToken cancellationToken) => Task.FromResult(true);
}
