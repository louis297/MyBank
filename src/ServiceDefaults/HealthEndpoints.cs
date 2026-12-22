using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace MyBank.ServiceDefaults;

/// <summary>The two health checks and their body (SK3 R7, "Routes and wire shapes").</summary>
internal static class HealthEndpoints
{
    public const string AlivePath = "/alive";
    public const string HealthPath = "/health";

    /// <summary>The checks of R8, in their order: a name and the module connection string it uses.</summary>
    public static readonly (string Check, string ConnectionString)[] DatabaseChecks =
    [
        ("database:core", "Core"),
        ("database:channels", "Channels"),
        ("database:payments", "Payments"),
    ];

    public static HealthCheckOptions Options(bool runChecks) => new()
    {
        Predicate = _ => runChecks,
        AllowCachingResponses = true,
        ResultStatusCodes =
        {
            [HealthStatus.Healthy] = StatusCodes.Status200OK,
            // A degraded check still lets the host do its work (CH2 R47).
            [HealthStatus.Degraded] = StatusCodes.Status200OK,
            [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
        },
        ResponseWriter = Write,
    };

    private static async Task Write(HttpContext context, HealthReport report)
    {
        var registrations = context.RequestServices.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Select(registration => registration.Name)
            .ToList();

        context.Response.ContentType = "application/json";
        context.Response.Headers.CacheControl = "no-store";

        await using var json = new Utf8JsonWriter(context.Response.Body);
        json.WriteStartObject();
        json.WriteString("status", Text(report.Status));
        json.WriteStartArray("checks");
        foreach (var (name, entry) in report.Entries.OrderBy(pair => registrations.IndexOf(pair.Key)))
        {
            json.WriteStartObject();
            json.WriteString("name", name);
            json.WriteString("status", Text(entry.Status));
            foreach (var (field, value) in entry.Data)
            {
                // A field of the check's own (CH9 R28). Whoever reaches /health reads it.
                json.WriteString(field, Convert.ToString(value, CultureInfo.InvariantCulture));
            }

            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
        await json.FlushAsync(context.RequestAborted);
    }

    private static string Text(HealthStatus status) => status switch
    {
        HealthStatus.Healthy => "healthy",
        HealthStatus.Degraded => "degraded",
        _ => "unhealthy",
    };
}
