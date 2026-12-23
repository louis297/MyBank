using System.Net.Sockets;
using System.Text;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// A request written by hand on a socket, for what HttpClient will not send as it is: two Authorization headers,
/// a header value with white space at its end, or a body in chunks that are not well formed. Gives back the status and
/// the whole response as text.
/// </summary>
public static class RawRequest
{
    public static Task<(int Status, string Text)> Send(Uri address, string method, string path, params string[] headers) =>
        SendWithBody(address, method, path, string.Empty, headers);

    /// <summary>Sends the text after the headers, as it is: the test gives the header that says how it is framed.</summary>
    public static async Task<(int Status, string Text)> SendWithBody(Uri address, string method, string path, string body, params string[] headers)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(address.Host, address.Port);
        await using var stream = client.GetStream();
        await stream.WriteAsync(Bytes(address, method, path, body, headers));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = await reader.ReadToEndAsync();
        var status = int.Parse(text.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
        return (status, text);
    }

    /// <summary>Sends the text after the headers, waits until the server has had time to read it, and resets the connection.</summary>
    public static async Task BreakOff(Uri address, string method, string path, string body, params string[] headers)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(address.Host, address.Port);
        await client.GetStream().WriteAsync(Bytes(address, method, path, body, headers));
        await Task.Delay(200);
        client.LingerState = new LingerOption(enable: true, seconds: 0);
    }

    private static byte[] Bytes(Uri address, string method, string path, string body, string[] headers)
    {
        var request = new StringBuilder();
        request.Append($"{method} {path} HTTP/1.1\r\nHost: {address.Authority}\r\nConnection: close\r\n");
        foreach (var header in headers)
        {
            request.Append(header).Append("\r\n");
        }

        request.Append("\r\n").Append(body);
        return Encoding.ASCII.GetBytes(request.ToString());
    }
}
