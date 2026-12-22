using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Channels.Backend;

namespace MyBank.Channels.Health;

/// <summary>
/// The health check <c>channels:backend</c> (CH9 R28): healthy when the last question of the backend watch was
/// answered, and degraded when it was not, and until the first one has ended. It is never unhealthy: a feed is served
/// without the backend. It asks the backend nothing itself.
/// </summary>
public sealed class BackendHealthCheck(BackendWatch watch) : IHealthCheck
{
    public const string Name = "channels:backend";

    /// <summary>The check's own field: the last business date the watch was given.</summary>
    public const string BusinessDateField = "businessDate";

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var data = watch.BusinessDate is { } date ? new Dictionary<string, object> { [BusinessDateField] = date.ToString() } : null;
        return Task.FromResult(watch.Answered ? HealthCheckResult.Healthy(data: data) : HealthCheckResult.Degraded("The backend did not answer.", data: data));
    }
}
