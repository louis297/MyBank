namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>The clock of work that a test holds open where it reads the time, once it has its locks and before it writes.</summary>
public sealed class HeldClock(TimeProvider clock) : TimeProvider, IDisposable
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource _came = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _goOn = new();

    /// <summary>Is done when the work has come there.</summary>
    public Task Came => _came.Task.WaitAsync(Soon);

    public void GoOn() => _goOn.Set();

    public override DateTimeOffset GetUtcNow()
    {
        _came.TrySetResult();
        return _goOn.Wait(Soon) ? clock.GetUtcNow() : throw new TimeoutException("The test did not let the work go on.");
    }

    public void Dispose() => _goOn.Dispose();
}
