using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyBank.Channels;

namespace MyBank.Channels.Tests.Support;

/// <summary>What the frame's tests assert of a response.</summary>
public static partial class Responses
{
    private static readonly string[] Members = ["status", "kind", "title", "detail", "traceId"];

    /// <summary>The error kinds of the description.</summary>
    private static readonly string[] Kinds =
    [
        "invalidRequest", "unknownCursor", "unauthenticated", "unknownAccount", "unknownStatement", "unknownRoute",
        "instructionIdReused", "internalError", "feedStopped", "statementNotReady", "unavailable",
    ];

    /// <summary>The response carries both headers of R17.</summary>
    public static void HasContractHeaders(HttpResponseMessage response)
    {
        Assert.That(response.Headers.TryGetValues(ContractVersion.Header, out var versions), Is.True, $"no {ContractVersion.Header}");
        Assert.That(versions, Is.EqualTo(new[] { ContractVersion.Landed }));
        Assert.That(response.Headers.TryGetValues("Cache-Control", out var cache), Is.True, "no Cache-Control");
        Assert.That(cache, Is.EqualTo(new[] { "no-store" }));
    }

    public static void HasNoContractHeader(HttpResponseMessage response) =>
        Assert.That(response.Headers.Contains(ContractVersion.Header), Is.False);

    /// <summary>
    /// An error of R18 with the status and kind: application/problem+json, both headers, and a body that the schema
    /// Error takes in the closed reading. Gives back the body.
    /// </summary>
    public static async Task<JsonElement> IsError(HttpResponseMessage response, HttpStatusCode status, string kind)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        HasContractHeaders(response);

        var text = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(text).RootElement.Clone();
        Assert.That(body.ValueKind, Is.EqualTo(JsonValueKind.Object), text);
        var names = body.EnumerateObject().Select(member => member.Name).ToList();
        Assert.That(names, Is.SubsetOf(Members), text);
        Assert.That(names, Is.SupersetOf(new[] { "status", "kind", "title", "traceId" }), text);
        Assert.That(body.GetProperty("status").ValueKind, Is.EqualTo(JsonValueKind.Number), text);
        Assert.That(body.GetProperty("status").GetInt32(), Is.EqualTo((int)status), text);
        Assert.That(body.GetProperty("kind").GetString(), Is.EqualTo(kind).And.AnyOf(Kinds), text);
        Assert.That(body.GetProperty("title").GetString(), Has.Length.InRange(1, 140), text);
        Assert.That(body.GetProperty("traceId").GetString(), Does.Match(TraceId()), text);
        if (body.TryGetProperty("detail", out var detail))
        {
            Assert.That(detail.ValueKind, Is.EqualTo(JsonValueKind.String), text);
            Assert.That(detail.GetString(), Has.Length.InRange(1, 500), text);
        }

        return body;
    }

    /// <summary>A trace id of R24: 32 hexadecimal digits in lower case.</summary>
    [GeneratedRegex("^[0-9a-f]{32}$")]
    public static partial Regex TraceId();
}
