using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MyBank.Hosts.Tests.Support;

/// <summary>
/// A host started as a process of its own (SK3, Test list): the host's built assembly, with an environment the
/// test writes and nothing else, listening at a port of the loopback interface that the test picked.
/// </summary>
public sealed class HostProcess : IAsyncDisposable
{
    private const int SigTerm = 15;

    private static readonly ConcurrentDictionary<int, bool> PortsGiven = new();

    private readonly Process _process;
    private readonly ConcurrentQueue<string> _lines = new();
    private readonly HttpClient _client;

    private HostProcess(Process process, int port)
    {
        _process = process;
        Port = port;
        _client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = RequestLimit };
    }

    /// <summary>
    /// How long one request of a test may take. The first request that uses a module's store is slow on a busy machine:
    /// the host then compiles EF Core and builds the module's model.
    /// </summary>
    public static readonly TimeSpan RequestLimit = TimeSpan.FromSeconds(60);

    public int Port { get; }

    public HttpClient Client => _client;

    /// <summary>Everything the process wrote so far, to its standard output and its standard error.</summary>
    public string Output => string.Join('\n', _lines);

    /// <summary>True when a request to /alive was ever answered.</summary>
    public bool EverAnswered { get; private set; }

    /// <summary>
    /// A port of the loopback interface that nothing listens at, never given twice in one run. It is below the range
    /// that Linux gives outgoing connections (32768 and up): a host binds its port seconds after the test picked it,
    /// and a port of that range can by then be the near end of some connection of another test.
    /// </summary>
    public static int FreeLoopbackPort()
    {
        while (true)
        {
            var port = Random.Shared.Next(20000, 32000);
            if (!PortsGiven.TryAdd(port, true))
            {
                continue;
            }

            try
            {
                using var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start();
                return port;
            }
            catch (SocketException)
            {
                // Something listens there. Another is picked.
            }
        }
    }

    /// <summary>Starts a host, with ASPNETCORE_URLS at the given port and the given variables, and nothing else.</summary>
    public static HostProcess Start(string host, int port, IReadOnlyDictionary<string, string> variables)
    {
        var assembly = AssemblyOf(host);
        var start = new ProcessStartInfo(DotnetHost())
        {
            ArgumentList = { "exec", assembly },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
        };
        start.Environment.Clear();
        start.Environment["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}";
        foreach (var (name, value) in variables)
        {
            start.Environment[name] = value;
        }

        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        var started = new HostProcess(process, port);
        process.OutputDataReceived += (_, line) => started.Keep(line.Data);
        process.ErrorDataReceived += (_, line) => started.Keep(line.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return started;
    }

    /// <summary>Waits until /alive answers 200; false when the process exited first or the time ran out.</summary>
    public async Task<bool> WaitUntilAlive(TimeSpan? limit = null)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < (limit ?? TimeSpan.FromSeconds(60)))
        {
            if (await Answers())
            {
                return true;
            }

            if (_process.HasExited)
            {
                return false;
            }

            await Task.Delay(100);
        }

        return false;
    }

    /// <summary>
    /// Asks /health until it answers with the given status, or the time runs out, and gives back the last answer. Each
    /// check has 5 seconds (SK3 R8, CH2 R47), and the first answer of a host that has just started can be 503 on a busy
    /// machine, for the reason <see cref="RequestLimit"/> gives. It says how the host is at that moment, not for good.
    /// </summary>
    public async Task<HttpResponseMessage> HealthOnceItAnswers(HttpStatusCode status, HttpClient? client = null, TimeSpan? limit = null)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var response = await (client ?? _client).GetAsync("/health");
            if (response.StatusCode == status || clock.Elapsed >= (limit ?? TimeSpan.FromSeconds(60)))
            {
                return response;
            }

            response.Dispose();
            await Task.Delay(200);
        }
    }

    /// <summary>
    /// Asks /health until it answers 200 with a body as the test expects, or the time runs out, and gives back the last
    /// status and body. One check can be as expected while another, of a host that has just started, still makes the
    /// answer 503: see <see cref="HealthOnceItAnswers"/>.
    /// </summary>
    public async Task<(HttpStatusCode Status, string Body)> HealthOnce(Func<JsonElement, bool> expected, TimeSpan? limit = null)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            using var response = await _client.GetAsync("/health");
            var body = await response.Content.ReadAsStringAsync();
            using var json = JsonDocument.Parse(body);
            if ((response.StatusCode == HttpStatusCode.OK && expected(json.RootElement)) || clock.Elapsed >= (limit ?? TimeSpan.FromSeconds(60)))
            {
                return (response.StatusCode, body);
            }

            await Task.Delay(200);
        }
    }

    /// <summary>Waits for the process to exit, asking /alive all the while; gives back the exit code.</summary>
    public async Task<int> WaitForExit(TimeSpan? limit = null)
    {
        using var timeout = new CancellationTokenSource(limit ?? TimeSpan.FromSeconds(120));
        while (!_process.HasExited)
        {
            await Answers();
            try
            {
                await Task.Delay(100, timeout.Token);
            }
            catch (OperationCanceledException)
            {
                Assert.Fail($"The host did not exit in time. It wrote:\n{Output}");
            }
        }

        await _process.WaitForExitAsync(timeout.Token);
        return _process.ExitCode;
    }

    /// <summary>Asks the process to stop, as a container runtime does: SIGTERM.</summary>
    public void Terminate()
    {
        if (!_process.HasExited && Kill(_process.Id, SigTerm) != 0)
        {
            throw new InvalidOperationException($"kill failed with errno {Marshal.GetLastPInvokeError()}.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }

        _process.Dispose();
    }

    private async Task<bool> Answers()
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var response = await _client.GetAsync("/alive", limit.Token);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                EverAnswered = true;
                return true;
            }
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
        }

        return false;
    }

    private void Keep(string? line)
    {
        if (line is not null)
        {
            _lines.Enqueue(line);
        }
    }

    private static string AssemblyOf(string host) =>
        typeof(HostProcess).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == $"host:{host}")
            .Value!;

    /// <summary>The dotnet host that runs the tests, which runs a host's assembly too.</summary>
    private static string DotnetHost() =>
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } path ? path : "dotnet";

    [DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);
}
