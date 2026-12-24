using MyBank.Platform;

namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>A use case in a module transaction that does its work and then stays open, until the test lets it end (CL1 R32).</summary>
public sealed class HeldUseCase<T> : IAsyncDisposable
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource<T> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task _run;

    public HeldUseCase(ModuleTransactions transactions, Func<ModuleTransaction, CancellationToken, Task<T>> work) =>
        _run = transactions.Run(
            async (transaction, token) =>
            {
                var value = await work(transaction, token);
                _done.TrySetResult(value);
                await _end.Task;
                return value;
            },
            CancellationToken.None);

    /// <summary>What its work gave, when it is done. The transaction is still open then.</summary>
    public async Task<T> Gave()
    {
        await (await Task.WhenAny(_done.Task, _run)).WaitAsync(Soon);
        return await _done.Task.WaitAsync(Soon);
    }

    /// <summary>Lets it end, and commit.</summary>
    public async Task End()
    {
        _end.TrySetResult();
        await _run.WaitAsync(Soon);
    }

    public async ValueTask DisposeAsync()
    {
        _end.TrySetResult();
        await _run.WaitAsync(Soon).ContinueWith(_ => { }, TaskScheduler.Default);
    }
}
