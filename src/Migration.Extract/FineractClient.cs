namespace MyBank.Migration.Extract;

/// <summary>MG4 R7 and R8: the extract's own client of Fineract's API. It sends nothing yet.</summary>
internal sealed class FineractClient : IDisposable
{
    private readonly HttpMessageHandler _handler;

    public FineractClient(ExtractSettings settings, HttpMessageHandler handler, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(time);
        _handler = handler;
    }

    public static HttpMessageHandler Sockets() => new SocketsHttpHandler();

    public Task<Member> Get(string path) => Task.FromResult(new Member(path, string.Empty, default));

    public void Dispose() => _handler.Dispose();
}
