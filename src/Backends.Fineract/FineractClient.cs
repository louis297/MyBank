using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MyBank.Backends.Fineract;

/// <summary>
/// The adapter's client for Fineract's API (CH9 R7 to R9). It sends GET requests and nothing else, each once, and
/// each with a time limit that it measures through the clock it was given.
/// </summary>
internal sealed class FineractClient(FineractSettings settings, HttpMessageHandler handler, TimeProvider time, TimeSpan limit) : IDisposable
{
    /// <summary>The time limit of a request (R9).</summary>
    public static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http = new(handler) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly string _base = settings.BaseAddress.AbsoluteUri.TrimEnd('/');
    private readonly AuthenticationHeaderValue _credential =
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.User}:{settings.Password}")));

    /// <summary>
    /// The handler over sockets: a request goes to the base address and nowhere else, so neither a redirect nor a proxy
    /// is given the credential, and no cookie is kept from one read to the next (R3, R5).
    /// </summary>
    public static HttpMessageHandler Sockets() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    /// <summary>
    /// Reads a path below the base address. Throws <see cref="UnreachableException"/> when there was no answer, the
    /// credential was refused, or the response was unusable (R8).
    /// </summary>
    public async Task<FineractResponse> Get(string path, string query, CancellationToken cancellationToken)
    {
        var read = "GET " + path;
        var (status, body) = await Send(read, path, query, cancellationToken);
        var json = Json(body);
        if (status is >= 200 and <= 299)
        {
            return json is { } answer
                ? new FineractResponse.Answer(read, status, answer)
                : throw new UnreachableException($"{read}: an unusable answer with the status {status}: its body is not JSON");
        }

        if (status == 401)
        {
            throw new UnreachableException($"{read}: the credential was refused, with the status 401");
        }

        if (status is >= 400 and <= 499 && json is { } refused && Code(refused) is { } code)
        {
            return new FineractResponse.Refusal(read, status, code, EntryCodes(refused));
        }

        throw new UnreachableException($"{read}: an unusable response with the status {status}");
    }

    /// <summary>Sends the request once and gives back the status and the whole body, both within the time limit.</summary>
    private async Task<(int Status, byte[] Body)> Send(string read, string path, string query, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _base + path + (query.Length == 0 ? string.Empty : "?" + query));
        request.Headers.Add("Fineract-Platform-TenantId", settings.Tenant);
        request.Headers.Authorization = _credential;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var timer = new CancellationTokenSource(limit, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, cancellationToken);
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token);
            return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(either.Token));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UnreachableException($"{read}: no answer within {limit.TotalSeconds:0} seconds");
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            throw new UnreachableException($"{read}: no answer ({(error as HttpRequestException)?.HttpRequestError ?? HttpRequestError.Unknown})");
        }
    }

    private static JsonElement? Json(byte[] body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Code(JsonElement body) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty("userMessageGlobalisationCode", out var code) && code.ValueKind == JsonValueKind.String
            ? code.GetString()
            : null;

    private static string[] EntryCodes(JsonElement body) =>
        body.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array
            ? [.. errors.EnumerateArray().Select(Code).OfType<string>()]
            : [];

    public void Dispose() => _http.Dispose();
}
