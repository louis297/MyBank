using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG1 R15, R18: the tooling's client for Fineract's API. Every request goes below the base address with the
/// tenant header, basic authentication and <c>Accept: application/json</c>. It is sent once, and has 60 seconds.
/// The client does not interpret an answer's body.
/// </summary>
public sealed class FineractClient
{
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(60);

    private readonly HttpClient _http;
    private readonly TimeProvider _time;
    private readonly string _base;
    private readonly string _tenant;
    private readonly AuthenticationHeaderValue _credential;

    public FineractClient(HttpMessageHandler handler, TimeProvider time, Uri baseAddress, string tenant, string user, string password)
    {
        // The time limit is measured through the TimeProvider, not by HttpClient's own clock (R21).
        _http = new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        _time = time;
        _base = baseAddress.AbsoluteUri.TrimEnd('/');
        _tenant = tenant;
        _credential = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
    }

    /// <summary>Sends one request. <paramref name="holdsPassword"/> marks a body that holds a password (R17).</summary>
    public async Task<FineractResult> Send(HttpMethod method, string path, JsonNode? body = null, bool holdsPassword = false)
    {
        using var request = new HttpRequestMessage(method, _base + path);
        request.Headers.Add("Fineract-Platform-TenantId", _tenant);
        request.Headers.Authorization = _credential;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        var (status, bytes) = await Exchange(_http, _time, request, method.Method, path);
        return ResponseReader.Read(method.Method, path, status, bytes, holdsPassword);
    }

    /// <summary>
    /// Sends a request once and reads its status and body, within <see cref="TimeLimit"/>. No response, or none in
    /// time, is a failure of the kind unreachable.
    /// </summary>
    internal static async Task<(int Status, byte[] Body)> Exchange(
        HttpClient http, TimeProvider time, HttpRequestMessage request, string method, string path)
    {
        using var limit = new CancellationTokenSource(TimeLimit, time);
        try
        {
            using var response = await http.SendAsync(request, limit.Token);
            var bytes = await response.Content.ReadAsByteArrayAsync(limit.Token);
            return ((int)response.StatusCode, bytes);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            // The exception's message is not kept: it can name what was sent.
            throw new FineractFailure(FailureKind.Unreachable, method, path, null);
        }
    }
}
