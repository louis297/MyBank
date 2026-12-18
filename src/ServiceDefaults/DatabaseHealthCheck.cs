using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

namespace MyBank.ServiceDefaults;

/// <summary>
/// One database check (SK3 R8): opens a connection with one module connection string and runs a statement that
/// gives back one value. Healthy when that succeeded within the limit. Why it failed goes to the log, at level
/// Warning, and never into the answer.
/// </summary>
internal sealed class DatabaseHealthCheck(
    string checkName,
    string connectionStringName,
    IConfiguration configuration,
    ILogger<DatabaseHealthCheck> logger) : IHealthCheck
{
    /// <summary>How long a check may take.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var connectionString = configuration.GetConnectionString(connectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            logger.LogWarning("Health check {Check} is unhealthy: the connection string {Name} is not set.", checkName, connectionStringName);
            return HealthCheckResult.Unhealthy();
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Limit);
        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = (int)Limit.TotalSeconds };
            await using var connection = new SqlConnection(builder.ConnectionString);
            await connection.OpenAsync(limit.Token);
            await using var command = new SqlCommand("SELECT 1", connection) { CommandTimeout = (int)Limit.TotalSeconds };
            await command.ExecuteScalarAsync(limit.Token);
            return HealthCheckResult.Healthy();
        }
        catch (SqlException error)
        {
            logger.LogWarning(
                "Health check {Check} is unhealthy: SQL Server error {Number}: {Message}", checkName, error.Number, error.Message);
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning(
                "Health check {Check} is unhealthy: the database did not answer within {Seconds} seconds.", checkName, Limit.TotalSeconds);
        }
        catch (Exception error) when (error is ArgumentException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            logger.LogWarning("Health check {Check} is unhealthy: {Kind}.", checkName, error.GetType().Name);
        }

        return HealthCheckResult.Unhealthy();
    }
}
