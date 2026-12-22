using Microsoft.Extensions.Hosting;

namespace MyBank.Channels;

/// <summary>What the work of Channels in a host waits for before it begins (CH2 R32, CH9 R27).</summary>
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
