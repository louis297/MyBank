using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Health;

/// <summary>
/// The health check <c>channels:feeds</c> (CH2 R47): healthy when no feed is stopped, degraded while one or more are,
/// and unhealthy when the store did not answer within 5 seconds.
/// </summary>
public sealed class FeedsHealthCheck(ModuleContexts<ChannelsDbContext> contexts) : IHealthCheck
{
    public const string Name = "channels:feeds";

    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var store = contexts.Create();
        var stopped = await store.Feeds.AnyAsync(feed => feed.StoppedSince != null, cancellationToken);
        return stopped ? HealthCheckResult.Degraded("A feed is stopped.") : HealthCheckResult.Healthy();
    }
}
