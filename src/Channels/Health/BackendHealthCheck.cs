using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Channels.Backend;
using MyBank.Platform;

namespace MyBank.Channels.Health;

/// <summary>
/// The health check <c>channels:backend</c> (CH9 R28): healthy when the last question of the backend watch was
/// answered, and degraded when it was not, and until the first one has ended. It is never unhealthy: a feed is served
/// without the backend. It asks the backend nothing itself, and says which it is (CO2 R20).
/// </summary>
public sealed class BackendHealthCheck(BackendWatch watch, HostBackend backend) : IHealthCheck
{
    public const string Name = "channels:backend";

    /// <summary>The name of the host's backend (CO2 R20). It is always there.</summary>
    public const string BackendField = "backend";

    /// <summary>A field of the check's own: the last business date the watch was given.</summary>
    public const string BusinessDateField = "businessDate";

    /// <summary>When the backend last answered (CH7 R26).</summary>
    public const string AnsweredField = "answeredDateTime";

    /// <summary>Since when it has not (CH7 R26): there only while it does not.</summary>
    public const string UnreachableSinceField = "unreachableSinceDateTime";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var picture = watch.Picture;
        var data = new Dictionary<string, object> { [BackendField] = backend.Name };
        if (picture.BusinessDate is { } date)
        {
            data[BusinessDateField] = date.ToString();
        }

        if (picture.AnsweredAt is { } answeredAt)
        {
            data[AnsweredField] = InstantText.Of(answeredAt);
        }

        if (picture.UnansweredSince is { } since)
        {
            data[UnreachableSinceField] = InstantText.Of(since);
        }

        return Task.FromResult(picture.Answered == true ? HealthCheckResult.Healthy(data: data) : HealthCheckResult.Degraded("The backend did not answer.", data: data));
    }
}
