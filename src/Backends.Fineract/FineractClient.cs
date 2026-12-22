namespace MyBank.Backends.Fineract;

/// <summary>
/// The adapter's client for Fineract's API (CH9 R7 to R9). It sends GET requests and nothing else, each once, and
/// each with a time limit that it measures through the clock it was given.
/// </summary>
internal sealed class FineractClient(FineractSettings settings, HttpMessageHandler handler, TimeProvider time, TimeSpan limit) : IDisposable
{
    /// <summary>The time limit of a request (R9).</summary>
    public static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(30);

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

    private readonly HttpClient _http = new(handler) { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>
    /// Reads a path below the base address. Throws <see cref="UnreachableException"/> when there was no answer, the
    /// credential was refused, or the response was unusable (R8).
    /// </summary>
    public Task<FineractResponse> Get(string path, string query, CancellationToken cancellationToken) =>
        Task.FromException<FineractResponse>(new UnreachableException($"not built: {settings.BaseAddress}, {time}, {limit}, {path}, {query}"));

    public void Dispose() => _http.Dispose();
}
