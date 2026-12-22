using System.Net;
using System.Text;

namespace MyBank.Backends.Fineract.Tests.Support;

/// <summary>In place of the network: answers the requests with what the test queued, in order, and keeps each.</summary>
internal sealed class CannedHandler : HttpMessageHandler
{
    private readonly Queue<(int Status, byte[] Body)> _answers = new();
    private readonly List<SentRequest> _sent = [];

    public IReadOnlyList<SentRequest> Sent => _sent;

    public CannedHandler Then(int status, string body)
    {
        _answers.Enqueue((status, Encoding.UTF8.GetBytes(body)));
        return this;
    }

    public CannedHandler ThenCanned(int status, string name)
    {
        _answers.Enqueue((status, Canned.Body(name)));
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var body = request.Content?.ReadAsStream(cancellationToken) ?? Stream.Null;
        using var reader = new StreamReader(body);
        _sent.Add(new SentRequest(
            request.Method.Method,
            request.RequestUri!.AbsoluteUri,
            request.Headers.ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase),
            reader.ReadToEnd()));
        var (status, answer) = _answers.Dequeue();
        return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(answer) });
    }
}

/// <summary>A request the adapter sent.</summary>
internal sealed record SentRequest(string Method, string Url, IReadOnlyDictionary<string, string> Headers, string Body);
