using System.Net;
using System.Text.Json;

namespace MyBank.Platform.Tests.Support;

/// <summary>What the operator frame's tests assert of a response.</summary>
public static class OperatorResponses
{
    /// <summary>
    /// An error of R53 with the status and kind: application/problem+json, Cache-Control: no-store, no contract version,
    /// and a body with status, kind, title, traceId and perhaps detail, and no other member. Gives back the body.
    /// </summary>
    public static async Task<JsonElement> IsError(HttpResponseMessage response, HttpStatusCode status, string kind, bool withDetail = false)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        HasFrameHeaders(response);
        var text = await response.Content.ReadAsStringAsync();
        var body = JsonDocument.Parse(text).RootElement.Clone();
        string[] members = withDetail ? ["status", "kind", "title", "detail", "traceId"] : ["status", "kind", "title", "traceId"];
        Assert.That(body.EnumerateObject().Select(member => member.Name), Is.EquivalentTo(members), text);
        Assert.That(body.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
        Assert.That(body.GetProperty("kind").GetString(), Is.EqualTo(kind));
        Assert.That(body.GetProperty("title").GetString(), Is.Not.Empty);
        Assert.That(body.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        return body;
    }

    /// <summary>Cache-Control: no-store, and no MyBank-Contract-Version.</summary>
    public static void HasFrameHeaders(HttpResponseMessage response)
    {
        Assert.That(response.Headers.TryGetValues("Cache-Control", out var cache), Is.True, "no Cache-Control");
        Assert.That(cache, Is.EqualTo(new[] { "no-store" }));
        Assert.That(response.Headers.Contains("MyBank-Contract-Version"), Is.False);
    }

    public static async Task IsEmpty404(HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
    }
}
