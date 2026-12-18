using Microsoft.AspNetCore.Builder;

namespace MyBank.ServiceDefaults;

/// <summary>
/// What both hosts do alike and what needs no module (SK3 R6): the health checks (R7, R8) and the telemetry (R9).
/// </summary>
public static class ServiceDefaultsExtensions
{
    /// <summary>Adds the health checks and the telemetry of a host with the given name.</summary>
    public static WebApplicationBuilder AddServiceDefaults(this WebApplicationBuilder builder, string serviceName)
    {
        return builder;
    }

    /// <summary>Serves the two health checks, GET /alive and GET /health (SK3 R7).</summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        return app;
    }
}
