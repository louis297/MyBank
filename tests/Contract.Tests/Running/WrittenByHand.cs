using System.Net;
using System.Text;
using MyBank.Channels.Tests.Support;

namespace MyBank.Contract.Tests;

/// <summary>
/// A request that is sent byte for byte as a test writes it, over a connection of its own (CH11 R19): an HTTP client may write a path
/// and a method anew. The response is given back as an HTTP client gives one, so that it passes through the same check as every other.
/// </summary>
internal static class WrittenByHand
{
    public static async Task<HttpResponseMessage> Send(Uri address, string method, string path, params string[] headers)
    {
        var (status, text) = await RawRequest.Send(address, method, path, headers);
        var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        var fields = text[..end].Split("\r\n").Skip(1).Select(line => line.Split(':', 2)).Select(pair => (Name: pair[0], Value: pair[1].Trim())).ToList();
        var body = Encoding.UTF8.GetBytes(text[(end + 4)..]);
        var isInChunks = fields.Exists(field => field.Name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase));

        var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(isInChunks ? Joined(body) : body) };
        foreach (var (name, value) in fields)
        {
            if (!response.Headers.TryAddWithoutValidation(name, value))
            {
                response.Content.Headers.TryAddWithoutValidation(name, value);
            }
        }

        return response;
    }

    /// <summary>The body whose chunks these are: each is its length in hexadecimal digits, a line end, its bytes and a line end.</summary>
    private static byte[] Joined(byte[] chunks)
    {
        var body = new List<byte>();
        for (var at = 0; ;)
        {
            var lineEnd = at + chunks.AsSpan(at).IndexOf("\r\n"u8);
            var length = Convert.ToInt32(Encoding.ASCII.GetString(chunks, at, lineEnd - at), 16);
            if (length == 0)
            {
                return [.. body];
            }

            body.AddRange(chunks.AsSpan(lineEnd + 2, length));
            at = lineEnd + 2 + length + 2;
        }
    }
}
