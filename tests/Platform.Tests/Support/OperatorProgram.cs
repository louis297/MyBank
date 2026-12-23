using System.Collections.Concurrent;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MyBank.Platform.Operator;

namespace MyBank.Platform.Tests.Support;

/// <summary>
/// A small web program of the test's own (CH2, Test list): the operator frame, with made-up routes and the operator
/// credentials that the test gives it, listening at two ports of the loopback interface, and called over HTTP. It
/// counts every byte that anything reads of a request's body, and every call of a route.
/// </summary>
public sealed class OperatorProgram : IAsyncDisposable
{
    /// <summary>The secret of the one operator credential, named ana, that a program has unless the test gives others.</summary>
    public const string Secret = "ana0123456789abcdefghijklmnopqrstuvw";

    /// <summary>The text of the exception that GET /operator/test/faults throws.</summary>
    public const string FaultText = "The made-up fault 3c9e.";

    private readonly WebApplication _app;
    private long _bodyBytesRead;
    private int _calls;

    private OperatorProgram(WebApplication app, CapturedLogs logs, Uri operatorAddress, Uri otherAddress)
    {
        _app = app;
        Logs = logs;
        OperatorAddress = operatorAddress;
        OtherAddress = otherAddress;
        Client = Make(operatorAddress, Secret);
        Anonymous = Make(operatorAddress, secret: null);
        Other = Make(otherAddress, Secret);
    }

    public Uri OperatorAddress { get; }

    public Uri OtherAddress { get; }

    /// <summary>A client of the operator listener that sends the good credential.</summary>
    public HttpClient Client { get; }

    /// <summary>A client of the operator listener that sends no credential.</summary>
    public HttpClient Anonymous { get; }

    /// <summary>A client of the program's other address, with the good credential.</summary>
    public HttpClient Other { get; }

    public CapturedLogs Logs { get; }

    public long BodyBytesRead => Interlocked.Read(ref _bodyBytesRead);

    public int RoutesCalled => Volatile.Read(ref _calls);

    /// <summary>Ends when GET /operator/test/slow-things, which never answers, has been called.</summary>
    public Task AtWork { get; private init; } = Task.CompletedTask;

    public static async Task<OperatorProgram> Start(IReadOnlyDictionary<string, string?>? configuration = null)
    {
        // Another test may take a free port before this one binds it: then the program starts again on two others.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await StartOnce(configuration);
            }
            catch (IOException) when (attempt < 5)
            {
            }
        }
    }

    private static async Task<OperatorProgram> StartOnce(IReadOnlyDictionary<string, string?>? configuration)
    {
        var operatorPort = FreeLoopbackPort();
        var otherPort = FreeLoopbackPort();
        var values = new Dictionary<string, string?>(configuration ?? Credentials(("ana", Secret)))
        {
            ["ASPNETCORE_URLS"] = $"http://127.0.0.1:{otherPort}",
            ["Operator:Url"] = $"http://127.0.0.1:{operatorPort}",
        };

        OperatorProgram? program = null;
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.Configuration.AddInMemoryCollection(values);
        builder.WebHost.UseKestrelCore().UseUrls(values["ASPNETCORE_URLS"]!);
        var logs = new CapturedLogs();
        builder.Logging.AddProvider(logs);
        builder.Services.AddRoutingCore();
        var atWork = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        builder.AddOperatorFrame(
        [
            .. Routes(() => Interlocked.Increment(ref program!._calls)),
            new OperatorRoute("GET", "/operator/test/slow-things", [], async (_, token) =>
            {
                atWork.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
                return new OperatorAnswer.TryAgainLater();
            }),
        ]);

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Request.Body = new CountingStream(context.Request.Body, count => Interlocked.Add(ref program!._bodyBytesRead, count));
            await next(context);
        });
        app.MapOperatorFrame();
        try
        {
            await app.StartAsync();
        }
        catch (IOException)
        {
            await app.DisposeAsync();
            throw;
        }

        program = new OperatorProgram(app, logs, new Uri($"http://127.0.0.1:{operatorPort}"), new Uri($"http://127.0.0.1:{otherPort}")) { AtWork = atWork.Task };
        return program;
    }

    /// <summary>
    /// The made-up routes: GET /operator/test/things, which gives back the operator's name; GET /operator/test/things/{thing}, which
    /// gives back the value of its parameter; POST /operator/test/things, with a field name, a string that must be there, and count, a
    /// whole number that may be left out; GET
    /// /operator/test/faults, which throws; POST /operator/test/busy, which gives "try again later"; and POST
    /// /operator/test/reused, which gives "request id reused".
    /// </summary>
    public static IReadOnlyList<OperatorRoute> Routes(Action called) =>
    [
        new("GET", "/operator/test/things", [], (request, _) =>
        {
            called();
            return Task.FromResult<OperatorAnswer>(new OperatorAnswer.Result(new { operatorName = request.OperatorName }));
        }),
        new("GET", "/operator/test/things/{thing}", [], (request, _) =>
        {
            called();
            return Task.FromResult<OperatorAnswer>(new OperatorAnswer.Result(new { thing = request.Values["thing"] }));
        }),
        new("POST", "/operator/test/things", [new("name", true, OperatorFieldType.String), new("count", false, OperatorFieldType.WholeNumber)], (_, _) =>
        {
            called();
            return Task.FromResult<OperatorAnswer>(new OperatorAnswer.Result(new { added = true }));
        }),
        new("GET", "/operator/test/faults", [], (_, _) =>
        {
            called();
            throw new InvalidOperationException(FaultText);
        }),
        new("POST", "/operator/test/busy", [], (_, _) =>
        {
            called();
            return Task.FromResult<OperatorAnswer>(new OperatorAnswer.TryAgainLater());
        }),
        new("POST", "/operator/test/reused", [], (_, _) =>
        {
            called();
            return Task.FromResult<OperatorAnswer>(new OperatorAnswer.RequestIdReused());
        }),
    ];

    /// <summary>The configuration of operator credentials: each a name and a secret.</summary>
    public static Dictionary<string, string?> Credentials(params (string Name, string Secret)[] credentials) =>
        credentials.ToDictionary(credential => $"Operator:Credentials:{credential.Name}", credential => (string?)credential.Secret);

    public static int FreeLoopbackPort()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        Anonymous.Dispose();
        Other.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private static HttpClient Make(Uri address, string? secret)
    {
        var client = new HttpClient { BaseAddress = address };
        if (secret is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        }

        return client;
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

/// <summary>Everything the program logged.</summary>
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
