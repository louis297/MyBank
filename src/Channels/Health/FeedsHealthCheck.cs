using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Channels.Store;
using MyBank.Platform;

namespace MyBank.Channels.Health;

/// <summary>
/// The health check <c>channels:feeds</c> (CH2 R47): healthy when no feed is stopped, degraded while one or more are,
/// and unhealthy when the store did not answer within 5 seconds. It says how many feeds there are and how they stand (CH7
/// R28), and names none: /health asks for no credential. A feed that is behind changes no status, and one that is withdrawn is
/// not counted (CH10 R27). It is degraded too while the bank is held at a jump of the business date, and says at which (CH10 R33).
/// </summary>
public sealed class FeedsHealthCheck(ModuleContexts<ChannelsDbContext> contexts) : IHealthCheck
{
    public const string Name = "channels:feeds";

    /// <summary>How many feeds there are.</summary>
    public const string FeedsField = "feeds";

    /// <summary>How many of them are stopped.</summary>
    public const string StoppedField = "stopped";

    /// <summary>How many have had no backend balance check that agreed.</summary>
    public const string UncheckedField = "unchecked";

    /// <summary>The earliest of the feeds' last checks that agreed. Left out when no feed has had one.</summary>
    public const string OldestCheckedField = "oldestCheckedDateTime";

    /// <summary>The business date of the jump that the bank is held at. Left out when it is held at none (CH10 R33).</summary>
    public const string HeldBusinessDateField = "heldBusinessDate";

    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await using var store = contexts.Create();

        // One statement over all the live feeds. With none there is no group, and so no row.
        var all = await store.LiveFeeds
            .GroupBy(_ => 1)
            .Select(feeds => new
            {
                Count = feeds.Count(),
                Stopped = feeds.Count(feed => feed.StoppedSince != null),
                Unchecked = feeds.Count(feed => feed.LastAgreedCheckAt == null),
                Oldest = feeds.Min(feed => feed.LastAgreedCheckAt),
            })
            .SingleOrDefaultAsync(cancellationToken);
        var data = new Dictionary<string, object>
        {
            [FeedsField] = all?.Count ?? 0,
            [StoppedField] = all?.Stopped ?? 0,
            [UncheckedField] = all?.Unchecked ?? 0,
        };
        if (all?.Oldest is { } oldest)
        {
            data[OldestCheckedField] = InstantText.Of(oldest);
        }

        var jump = await store.OpenJump(cancellationToken);
        if (jump is not null)
        {
            data[HeldBusinessDateField] = jump.ToDate.ToString();
        }

        return all?.Stopped > 0 ? HealthCheckResult.Degraded("A feed is stopped.", data: data)
            : jump is not null ? HealthCheckResult.Degraded("The bank is held at a jump of the business date.", data: data)
            : HealthCheckResult.Healthy(data: data);
    }
}
