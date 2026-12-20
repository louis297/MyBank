using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>The reads and writes of opening and of an advance, one request each, sent once (LG1 R18).</summary>
internal static class Requests
{
    /// <summary>A read. A refusal is reported; a failure goes up as it is, so that the command can name <c>start</c>.</summary>
    public static async Task<JsonElement> Get(FineractClient client, string path) =>
        await client.Send(HttpMethod.Get, path) switch
        {
            Answer answer => answer.Body,
            Refusal refusal => throw new ToolingException($"Reading GET {path}: {refusal}"),
            _ => throw new InvalidOperationException(),
        };

    /// <summary>
    /// A write, sent once. A refusal or a failure gives what <paramref name="stopped"/> makes of why, and it is not
    /// tried again.
    /// </summary>
    public static async Task<JsonElement> Write(
        FineractClient client, HttpMethod method, string path, JsonNode? body, Func<string, Exception?, ToolingException> stopped)
    {
        FineractResult result;
        try
        {
            result = await client.Send(method, path, body);
        }
        catch (FineractFailure failure)
        {
            throw stopped($"{failure.Message} Whether Fineract carried it out is not known.", failure);
        }

        return result switch
        {
            Answer answer => answer.Body,
            Refusal refusal => throw stopped($"{method.Method} {path}: {refusal}", null),
            _ => throw new InvalidOperationException(),
        };
    }
}
