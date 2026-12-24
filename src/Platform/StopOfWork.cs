using Microsoft.Extensions.Hosting;

namespace MyBank.Platform;

/// <summary>
/// How the scheduled work of a module in bank-worker stops (CH4 R24, CH5 R14, CL1 R20). Once the host is asked to stop, nothing new is begun,
/// and the piece of work that is under way has a while to come to its end.
/// </summary>
public sealed class StopOfWork : IAsyncDisposable
{
    /// <summary>How long the last piece of work has. A host gives all of its work together 30 seconds.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly CancellationTokenSource _asked;
    private readonly CancellationTokenSource _overdue = new();
    private readonly ITimer _patience;
    private readonly CancellationTokenRegistration _registration;

    /// <param name="stoppingToken">The token that the host gave the work.</param>
    /// <param name="lifetime">Says when the host is asked to stop, which is before it stops its works one after the other.</param>
    /// <param name="time">The clock that the while is measured by.</param>
    public StopOfWork(CancellationToken stoppingToken, IHostApplicationLifetime lifetime, TimeProvider time)
    {
        _asked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, lifetime.ApplicationStopping);
        _patience = time.CreateTimer(_ => _overdue.Cancel(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _registration = _asked.Token.Register(() => _patience.Change(Patience, Timeout.InfiniteTimeSpan));
    }

    /// <summary>Is cancelled when the host is asked to stop: nothing new is begun.</summary>
    public CancellationToken Asked => _asked.Token;

    /// <summary>Is cancelled a while later: what is still under way is cut off.</summary>
    public CancellationToken Overdue => _overdue.Token;

    public async ValueTask DisposeAsync()
    {
        // Each waits for a call of it that is under way, so nothing is cancelled that is gone already.
        await _registration.DisposeAsync();
        await _patience.DisposeAsync();
        _overdue.Dispose();
        _asked.Dispose();
    }
}
