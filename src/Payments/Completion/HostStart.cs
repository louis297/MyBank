using Microsoft.Extensions.Hosting;

namespace MyBank.Payments.Completion;

/// <summary>What the work of Payments in a host waits for before it begins (CH4 R24).</summary>
internal static class HostStart
{
    /// <summary>Waits until the host has started.</summary>
    public static async Task Started(this IHostApplicationLifetime lifetime, CancellationToken stoppingToken)
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(stoppingToken);
    }
}
