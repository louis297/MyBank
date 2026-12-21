using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace MyBank.Channels.Frame;

/// <summary>How the frame writes a result (CH1 R23) and an error (R18).</summary>
internal static class Writing
{
    public const string ResultMediaType = "application/json";
    public const string ErrorMediaType = "application/problem+json";

    /// <summary>A result: the status 200, as JSON.</summary>
    public static async Task Result(HttpContext context, object result)
    {
        context.Response.StatusCode = StatusCodes.Status200OK;
        context.Response.ContentType = ResultMediaType;
        await JsonSerializer.SerializeAsync(context.Response.Body, result, result.GetType(), JsonSerializerOptions.Web, context.RequestAborted);
    }

    /// <summary>An error: the members status, kind, title, detail when there is one, and traceId, in that order.</summary>
    public static async Task Error(HttpContext context, int status, ErrorKind kind, string? detail = null)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = ErrorMediaType;
        await using var json = new Utf8JsonWriter(context.Response.Body);
        json.WriteStartObject();
        json.WriteNumber("status", status);
        json.WriteString("kind", kind.Name);
        json.WriteString("title", kind.Title);
        if (detail is not null)
        {
            json.WriteString("detail", detail);
        }

        json.WriteString("traceId", ActivityTraceId.CreateRandom().ToHexString());
        json.WriteEndObject();
        await json.FlushAsync(context.RequestAborted);
    }
}
