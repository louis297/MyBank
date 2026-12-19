using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG1 R15, R18: the tooling's client for Fineract's API. Every request goes below the base address with the
/// tenant header, basic authentication and <c>Accept: application/json</c>. It is sent once, and has 60 seconds.
/// </summary>
public sealed class FineractClient
{
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(60);

    public FineractClient(HttpMessageHandler handler, TimeProvider time, Uri baseAddress, string tenant, string user, string password)
    {
    }

    /// <summary>Sends one request. <paramref name="holdsPassword"/> marks a body that holds a password (R17).</summary>
    public Task<FineractResult> Send(HttpMethod method, string path, JsonNode? body = null, bool holdsPassword = false) =>
        Task.FromResult<FineractResult>(new Refusal(0, string.Empty, [], null));
}
