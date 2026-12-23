using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace MyBank.ServiceDefaults;

/// <summary>
/// The telemetry of a host (SK3 R9): logs, metrics and traces over OTLP, when the configuration names an
/// endpoint. With no endpoint, nothing is registered and nothing is sent.
/// </summary>
internal static class Telemetry
{
    public const string EndpointVariable = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static void Add(WebApplicationBuilder builder, string serviceName)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration[EndpointVariable]))
        {
            return;
        }

        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithMetrics(metrics => metrics
                // The meters of the bank's own code (CH2 R46): every one whose name begins with "MyBank.".
                .AddMeter("MyBank.*")
                .AddAspNetCoreInstrumentation()
                .AddRuntimeInstrumentation())
            .WithTracing(tracing => tracing
                // Every request is traced, also one whose caller says in its traceparent that it records nothing itself.
                .SetSampler(new AlwaysOnSampler())
                .AddAspNetCoreInstrumentation(aspNetCore => aspNetCore.Filter = IsNotAHealthCheck))
            // Reads OTEL_EXPORTER_OTLP_ENDPOINT, _PROTOCOL and _HEADERS from configuration.
            .UseOtlpExporter();
    }

    private static bool IsNotAHealthCheck(HttpContext context) =>
        !context.Request.Path.Equals(HealthEndpoints.AlivePath, StringComparison.OrdinalIgnoreCase) &&
        !context.Request.Path.Equals(HealthEndpoints.HealthPath, StringComparison.OrdinalIgnoreCase);
}
