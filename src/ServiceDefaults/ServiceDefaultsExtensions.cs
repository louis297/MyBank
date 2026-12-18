using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace MyBank.ServiceDefaults;

/// <summary>
/// What both hosts do alike and what needs no module (SK3 R6): the health checks (R7, R8) and the telemetry (R9).
/// </summary>
public static class ServiceDefaultsExtensions
{
    /// <summary>Adds the health checks and the telemetry of a host with the given name.</summary>
    public static WebApplicationBuilder AddServiceDefaults(this WebApplicationBuilder builder, string serviceName)
    {
        builder.Services.AddRoutingCore();

        var checks = builder.Services.AddHealthChecks();
        foreach (var (check, connectionString) in HealthEndpoints.DatabaseChecks)
        {
            checks.Add(new HealthCheckRegistration(
                check,
                services => ActivatorUtilities.CreateInstance<DatabaseHealthCheck>(services, check, connectionString),
                HealthStatus.Unhealthy,
                tags: null,
                timeout: DatabaseHealthCheck.Limit));
        }

        Telemetry.Add(builder, serviceName);
        return builder;
    }

    /// <summary>Serves the two health checks, GET /alive and GET /health (SK3 R7).</summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks(HealthEndpoints.AlivePath, HealthEndpoints.Options(runChecks: false));
        app.MapHealthChecks(HealthEndpoints.HealthPath, HealthEndpoints.Options(runChecks: true));
        return app;
    }
}
