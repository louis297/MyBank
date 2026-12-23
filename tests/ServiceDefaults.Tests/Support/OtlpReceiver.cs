using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MyBank.TestSupport.Otlp;

/// <summary>
/// An OTLP endpoint over HTTP (http/protobuf) on a port of the loopback interface, that keeps what it is sent
/// (SK3, Test list R9). It is an HttpListener and not an ASP.NET Core program, so that it makes no telemetry of
/// its own in a process that a program under test shares.
/// </summary>
public sealed class OtlpReceiver : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentQueue<Item> _items = new();
    private readonly Task _loop;

    private OtlpReceiver(int port)
    {
        Endpoint = new Uri($"http://127.0.0.1:{port}");
        _listener.Prefixes.Add($"{Endpoint}");
        _listener.Start();
        _loop = Task.Run(Serve);
    }

    /// <summary>The endpoint to give as OTEL_EXPORTER_OTLP_ENDPOINT, with OTEL_EXPORTER_OTLP_PROTOCOL http/protobuf.</summary>
    public Uri Endpoint { get; }

    /// <summary>Every item sent so far: log records, metrics and spans.</summary>
    public IReadOnlyList<Item> Items => [.. _items];

    public IEnumerable<Item> Logs => Items.Where(item => item.Signal == Signal.Logs);

    public IEnumerable<Item> Metrics => Items.Where(item => item.Signal == Signal.Metrics);

    public IEnumerable<Item> Spans => Items.Where(item => item.Signal == Signal.Traces);

    public static OtlpReceiver Start()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return new OtlpReceiver(port);
    }

    public void Dispose()
    {
        _listener.Close();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The listener was closed under the loop.
        }
    }

    private async Task Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception error) when (error is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            try
            {
                var body = await Read(context.Request);
                var signal = context.Request.Url?.AbsolutePath switch
                {
                    "/v1/logs" => Signal.Logs,
                    "/v1/metrics" => Signal.Metrics,
                    "/v1/traces" => Signal.Traces,
                    _ => (Signal?)null,
                };
                if (signal is { } known)
                {
                    foreach (var item in Decode(known, body))
                    {
                        _items.Enqueue(item);
                    }
                }

                context.Response.StatusCode = signal is null ? 404 : 200;
                context.Response.ContentType = "application/x-protobuf";
            }
            finally
            {
                context.Response.Close();
            }
        }
    }

    private static async Task<byte[]> Read(HttpListenerRequest request)
    {
        await using var bytes = new MemoryStream();
        var source = string.Equals(request.Headers["Content-Encoding"], "gzip", StringComparison.OrdinalIgnoreCase)
            ? new GZipStream(request.InputStream, CompressionMode.Decompress)
            : request.InputStream;
        await source.CopyToAsync(bytes);
        return bytes.ToArray();
    }

    /// <summary>
    /// Reads an Export*ServiceRequest of OTLP: for each resource its service.name, and for each log record its
    /// body, for each metric its name (for a gauge once for each data point, with its attributes), for each span its name and attributes.
    /// </summary>
    private static IEnumerable<Item> Decode(Signal signal, byte[] body)
    {
        foreach (var resourceItems in Protobuf.Messages(body, 1))
        {
            var serviceName = Protobuf.Messages(resourceItems, 1)
                .SelectMany(resource => Attributes(resource, 1))
                .Where(attribute => attribute.Key == "service.name")
                .Select(attribute => attribute.Value)
                .FirstOrDefault() ?? string.Empty;

            foreach (var scopeItems in Protobuf.Messages(resourceItems, 2))
            {
                foreach (var entry in Protobuf.Messages(scopeItems, 2))
                {
                    var points = signal == Signal.Metrics ? Protobuf.Messages(entry, 5).SelectMany(gauge => Protobuf.Messages(gauge, 1)).ToList() : [];
                    if (points.Count > 0)
                    {
                        foreach (var point in points)
                        {
                            yield return new Item(signal, serviceName, Protobuf.Strings(entry, 1).First(), Attributes(point, 7).ToDictionary(pair => pair.Key, pair => pair.Value));
                        }

                        continue;
                    }

                    yield return signal switch
                    {
                        Signal.Logs => new Item(signal, serviceName, AnyValueText(Protobuf.Messages(entry, 5).FirstOrDefault()), Empty),
                        Signal.Metrics => new Item(signal, serviceName, Protobuf.Strings(entry, 1).FirstOrDefault() ?? string.Empty, Empty),
                        _ => new Item(
                            signal,
                            serviceName,
                            Protobuf.Strings(entry, 5).FirstOrDefault() ?? string.Empty,
                            Attributes(entry, 9).GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.First().Value),
                            Convert.ToHexStringLower(Protobuf.Messages(entry, 1).FirstOrDefault().Span)),
                    };
                }
            }
        }
    }

    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();

    /// <summary>The KeyValue messages in a field, with their values as text.</summary>
    private static IEnumerable<KeyValuePair<string, string>> Attributes(ReadOnlyMemory<byte> message, int field) =>
        Protobuf.Messages(message, field).Select(pair => new KeyValuePair<string, string>(
            Protobuf.Strings(pair, 1).FirstOrDefault() ?? string.Empty,
            AnyValueText(Protobuf.Messages(pair, 2).FirstOrDefault())));

    /// <summary>The string_value of an AnyValue, or an empty string when it holds another kind of value.</summary>
    private static string AnyValueText(ReadOnlyMemory<byte> anyValue) =>
        anyValue.IsEmpty ? string.Empty : Protobuf.Strings(anyValue, 1).FirstOrDefault() ?? string.Empty;

    public enum Signal
    {
        Logs,
        Metrics,
        Traces,
    }

    /// <summary>
    /// One log record, metric or span: the service that sent it, its text or name, its attributes, and for a span its
    /// trace id as 32 hexadecimal digits in lower case.
    /// </summary>
    public sealed record Item(Signal Signal, string ServiceName, string Name, IReadOnlyDictionary<string, string> Attributes, string TraceId = "");

    /// <summary>Just enough of the protobuf wire format to walk OTLP messages.</summary>
    private static class Protobuf
    {
        /// <summary>The length-delimited values of a field of a message, in order.</summary>
        public static IEnumerable<ReadOnlyMemory<byte>> Messages(ReadOnlyMemory<byte> message, int field)
        {
            var position = 0;
            while (position < message.Length)
            {
                var key = Varint(message.Span, ref position);
                var number = (int)(key >> 3);
                switch ((int)(key & 7))
                {
                    case 0:
                        Varint(message.Span, ref position);
                        break;
                    case 1:
                        position += 8;
                        break;
                    case 2:
                        var length = (int)Varint(message.Span, ref position);
                        if (number == field)
                        {
                            yield return message.Slice(position, length);
                        }

                        position += length;
                        break;
                    case 5:
                        position += 4;
                        break;
                    default:
                        throw new InvalidDataException($"Wire type {key & 7} is not read here.");
                }
            }
        }

        public static IEnumerable<string> Strings(ReadOnlyMemory<byte> message, int field) =>
            Messages(message, field).Select(bytes => Encoding.UTF8.GetString(bytes.Span));

        private static ulong Varint(ReadOnlySpan<byte> bytes, ref int position)
        {
            ulong value = 0;
            for (var shift = 0; ; shift += 7)
            {
                var next = bytes[position++];
                value |= (ulong)(next & 0x7F) << shift;
                if ((next & 0x80) == 0)
                {
                    return value;
                }
            }
        }
    }
}
