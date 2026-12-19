using System.Net;
using System.Net.Http.Headers;

namespace MyBank.Legacy.Tooling.Tests;

/// <summary>A request the handler was sent, as it was sent.</summary>
public sealed record SentRequest(
    string Method,
    Uri Uri,
    HttpRequestHeaders Headers,
    string? ContentType,
    string? Body)
{
    public string PathAndQuery => Uri.PathAndQuery;

    public string? Header(string name) => Headers.TryGetValues(name, out var values) ? string.Join(",", values) : null;
}

/// <summary>
/// A handler in place of the network. It answers each request with what <see cref="Respond"/> gives back, and
/// records every request it was sent.
/// </summary>
public sealed class CannedHandler : HttpMessageHandler
{
    private readonly object _gate = new();
    private readonly List<SentRequest> _sent = [];

    /// <summary>Gives the response to a request. By default every request gets 404 in the other shape.</summary>
    public Func<SentRequest, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
        (_, _) => Task.FromResult(CannedResponse(404, "other-shape-404"));

    public IReadOnlyList<SentRequest> Sent
    {
        get
        {
            lock (_gate)
            {
                return [.. _sent];
            }
        }
    }

    /// <summary>A response with a status and a JSON body.</summary>
    public static HttpResponseMessage Response(int status, byte[] body)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(body) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return response;
    }

    /// <summary>A response with a status and a canned body.</summary>
    public static HttpResponseMessage CannedResponse(int status, string name) => Response(status, Canned.Body(name));

    /// <summary>Answers every request with the same canned body.</summary>
    public void Always(int status, string name) => Respond = (_, _) => Task.FromResult(CannedResponse(status, name));

    /// <summary>Never answers: the request waits until it is cancelled.</summary>
    public void Never() => Respond = async (_, token) =>
    {
        await Task.Delay(Timeout.Infinite, token);
        throw new InvalidOperationException("unreachable");
    };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(token);
        var sent = new SentRequest(
            request.Method.Method,
            request.RequestUri!,
            request.Headers,
            request.Content?.Headers.ContentType?.MediaType,
            body);
        lock (_gate)
        {
            _sent.Add(sent);
        }

        return await Respond(sent, token);
    }
}
