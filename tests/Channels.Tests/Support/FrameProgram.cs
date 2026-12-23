using System.Collections.Concurrent;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Channels;
using MyBank.Channels.Frame;
using MyBank.ServiceDefaults;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// A small web program of the test's own (CH1, Test list): ServiceDefaults, the frame, a route table that the test
/// gives it, and an answer of the test's own to who is the caller (CH7 R36), listening on a port of the loopback interface and
/// called in process. It counts every byte that anything reads of a request's body.
/// </summary>
public sealed class FrameProgram : IAsyncDisposable
{
    /// <summary>The secret of the one credential a program has unless the test gives others.</summary>
    public const string Secret = "local0123456789abcdefghijklmnopqrstuv";

    private readonly WebApplication _app;
    private readonly Calls _calls;
    private long _bodyBytesRead;
    private bool _stopped;

    private FrameProgram(WebApplication app, CapturedLogs logs, Calls calls)
    {
        _app = app;
        _calls = calls;
        Logs = logs;
        Client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
        Anonymous = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
    }

    /// <summary>A client that sends the good credential with every request.</summary>
    public HttpClient Client { get; }

    /// <summary>A client that sends no credential.</summary>
    public HttpClient Anonymous { get; }

    public CapturedLogs Logs { get; }

    /// <summary>How many bytes of request bodies anything in the program read.</summary>
    public long BodyBytesRead => Interlocked.Read(ref _bodyBytesRead);

    /// <summary>How many times a route of the made-up routes was called.</summary>
    public int RoutesCalled => _calls.Count;

    /// <summary>
    /// The made-up routes: GET and POST /v1/things, GET /v1/things/{id}, GET /v1/faults, which throws, and GET
    /// /v1/late-faults, whose result throws after the frame began to write it. GET /v1/asked answers what it was given,
    /// and has the query parameters cursor and limit. GET /v1/refused gives back an error with no detail, and GET
    /// /v1/refused-with-detail one with a detail. GET /v1/papers gives back a document, and GET /v1/papers/{id} fails while
    /// it makes one. Each call is counted.
    /// </summary>
    public static IReadOnlyList<ContractRoute> Routes(Calls calls) =>
    [
        new("GET", "/v1/things", [], (_, _) => calls.Result(new { name = "thing", count = 2 })),
        new("POST", "/v1/things", [], (_, _) => calls.Result(new { added = true })),
        new("GET", "/v1/things/{id}", [], (request, _) => calls.Result(new { id = request.Values["id"] })),
        new("GET", "/v1/faults", [], (_, _) => calls.Answer<ContractAnswer>(new InvalidOperationException(FaultText))),
        new("GET", "/v1/late-faults", [], (_, _) => calls.Result(new { things = ThingsThatFail() })),
        new("GET", "/v1/asked", ["cursor", "limit"], (request, _) => calls.Result(new { caller = request.CorporateCustomerId, query = request.Query })),
        new("GET", "/v1/refused", [], (_, _) => calls.Answer<ContractAnswer>(new ContractAnswer.Error(ErrorKind.UnknownAccount))),
        new("GET", "/v1/refused-with-detail", [], (_, _) => calls.Answer<ContractAnswer>(new ContractAnswer.Error(ErrorKind.InvalidRequest, RefusalDetail))),
        new("GET", "/v1/papers", [], (_, _) => calls.Answer<ContractAnswer>(new ContractAnswer.Document("application/xml", Paper))),
        new("GET", "/v1/papers/{id}", [], (_, _) => calls.Answer<ContractAnswer>(new InvalidOperationException(FaultText))),
    ];

    /// <summary>The document that GET /v1/papers gives: bytes that nothing may add to or take from.</summary>
    public static readonly byte[] Paper = [.. "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<Paper>Te Whānau</Paper>\r\n \n"u8];

    /// <summary>The detail that GET /v1/refused-with-detail gives.</summary>
    public const string RefusalDetail = "The things are not in order.";

    /// <summary>More things than the frame holds back before it begins to write, and then a fault.</summary>
    private static IEnumerable<string> ThingsThatFail()
    {
        for (var thing = 0; thing < 10_000; thing++)
        {
            yield return "a thing of the test, one of many";
        }

        throw new InvalidOperationException(FaultText);
    }

    /// <summary>The text of the exception that GET /v1/faults throws.</summary>
    public const string FaultText = "The made-up fault 7f3a.";

    /// <summary>A program with the made-up routes. Its one credential is that of the corporate customer local, unless the test gives others.</summary>
    internal static Task<FrameProgram> Start(IReadOnlyDictionary<string, string?>? configuration = null, ICredentialCheck? credentials = null) =>
        Start(Routes, credentials ?? new CredentialsOfTest(("local", Secret)), configuration);

    /// <summary>A program with the given routes. With no answer of the test's own to who is the caller, the test composes the bank's.</summary>
    internal static async Task<FrameProgram> Start(
        Func<Calls, IReadOnlyList<ContractRoute>> made, ICredentialCheck? credentials, IReadOnlyDictionary<string, string?>? configuration = null, Action<WebApplicationBuilder>? more = null)
    {
        var calls = new Calls();
        var routes = made(calls);
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Configuration.AddInMemoryCollection(configuration ?? new Dictionary<string, string?>());
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        var logs = new CapturedLogs();
        builder.Logging.AddProvider(logs);

        builder.AddServiceDefaults("test-host");
        builder.AddChannels(routes);
        if (credentials is not null)
        {
            builder.Services.AddSingleton(credentials);
        }

        more?.Invoke(builder);

        var app = builder.Build();
        FrameProgram? program = null;
        app.Use(async (context, next) =>
        {
            context.Request.Body = new CountingStream(context.Request.Body, count => Interlocked.Add(ref program!._bodyBytesRead, count));
            await next(context);
        });
        app.MapDefaultEndpoints();
        app.MapChannels();
        await app.StartAsync();
        program = new FrameProgram(app, logs, calls);
        return program;
    }

    public async Task Stop()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        Anonymous.Dispose();
        await Stop();
    }

    /// <summary>Counts the calls of the routes, and gives back what a route answers, or throws what it throws.</summary>
    public sealed class Calls
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public Task<ContractAnswer> Result(object body) => Answer<ContractAnswer>(new ContractAnswer.Result(body));

        public Task<T> Answer<T>(object answer)
        {
            Interlocked.Increment(ref _count);
            return answer is Exception error ? throw error : Task.FromResult((T)answer);
        }
    }

    /// <summary>A request body that counts what is read of it.</summary>
    private sealed class CountingStream(Stream inner, Action<int> counted) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            counted(read);
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await inner.ReadAsync(buffer, cancellationToken);
            counted(read);
            return read;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

/// <summary>Every entry a program logged, with its level, category, text and exception.</summary>
public sealed class CapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<Entry> _entries = new();

    public IReadOnlyList<Entry> Entries => [.. _entries];

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public void Dispose()
    {
    }

    public sealed record Entry(LogLevel Level, string Category, string Message, Exception? Exception);

    private sealed class Logger(CapturedLogs owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner._entries.Enqueue(new Entry(logLevel, category, formatter(state, exception), exception));
    }
}
