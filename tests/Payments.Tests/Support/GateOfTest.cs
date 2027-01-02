namespace MyBank.Payments.Tests.Support;

/// <summary>A booking gate that a test opens and closes (CO2 R29). It is open when a test says nothing.</summary>
public sealed class GateOfTest : IBookingGate
{
    private volatile bool _closed;
    private volatile Exception? _throws;
    private int _asked;

    public bool Closed
    {
        get => _closed;
        set => _closed = value;
    }

    /// <summary>When set, each question throws it.</summary>
    public Exception? Throws
    {
        get => _throws;
        set => _throws = value;
    }

    /// <summary>How often it was asked.</summary>
    public int Asked => Volatile.Read(ref _asked);

    public Task<bool> IsOpen(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _asked);
        return _throws is { } error ? Task.FromException<bool>(error) : Task.FromResult(!_closed);
    }
}
