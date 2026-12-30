using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MyBank.Migration.Extract;

/// <summary>
/// MG4 R7 and R8: the extract's own client of Fineract's API. It sends nothing but <c>GET</c>, each request once, and
/// measures the time limit of each through the clock that it was given. Anything but an answer stops the extract.
/// </summary>
internal sealed class FineractClient(ExtractSettings settings, HttpMessageHandler handler, TimeProvider time) : IDisposable
{
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(60);

    private const string CodeMember = "userMessageGlobalisationCode";

    private readonly HttpClient _http = new(handler) { Timeout = Timeout.InfiniteTimeSpan };
    private readonly AuthenticationHeaderValue _credential =
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.User}:{settings.Password}")));

    /// <summary>
    /// The handler over sockets: a request goes to the base address and nowhere else, so neither a redirect nor a proxy is
    /// given the credential.
    /// </summary>
    public static HttpMessageHandler Sockets() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false };

    /// <summary>
    /// Reads a path, with its query, below the base address, and gives back the answer. A refusal, with its status and its
    /// error codes, and a failure of any kind are a <see cref="ReadStopped"/> that names the path.
    /// </summary>
    public async Task<Member> Get(string path)
    {
        var (status, bytes) = await Send(path);
        var body = Json(bytes);
        if (status is >= 200 and <= 299 && body is { } answer)
        {
            return new Member(path, string.Empty, answer);
        }

        if (status == 401)
        {
            throw new ReadStopped($"GET {path}: Fineract refused the credential (401).");
        }

        throw new ReadStopped(status is >= 400 and <= 499 && body is { } refusal && Code(refusal) is { } code
            ? $"GET {path}: Fineract refused ({status}): {string.Join("; ", [code, .. EntryCodes(refusal)])}."
            : $"GET {path}: Fineract gave an unexpected response, with the status {status}.");
    }

    /// <summary>Sends the request once and gives back the status and the whole body, both within the time limit.</summary>
    private async Task<(int Status, byte[] Body)> Send(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, settings.BaseAddress + path);
        request.Headers.Add("Fineract-Platform-TenantId", settings.Tenant);
        request.Headers.Authorization = _credential;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var limit = new CancellationTokenSource(TimeLimit, time);
        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(limit.Token));
        }
        catch (OperationCanceledException)
        {
            throw new ReadStopped($"GET {path}: Fineract is unreachable: it gave no response within {TimeLimit.TotalSeconds:0} seconds.");
        }
        catch (Exception error) when (error is HttpRequestException or IOException)
        {
            throw new ReadStopped($"GET {path}: Fineract is unreachable ({(error as HttpRequestException)?.HttpRequestError ?? HttpRequestError.Unknown}).");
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
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(CodeMember, out var code) && code.ValueKind == JsonValueKind.String ? code.GetString() : null;

    private static IEnumerable<string> EntryCodes(JsonElement body) =>
        body.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array ? errors.EnumerateArray().Select(Code).OfType<string>() : [];

    public void Dispose() => _http.Dispose();
}
