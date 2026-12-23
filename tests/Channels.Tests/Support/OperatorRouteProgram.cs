using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Platform.Operator;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests.Support;

/// <summary>A small program with the operator frame, the table of Channels, and the channel store.</summary>
internal sealed class OperatorRouteProgram : IAsyncDisposable
{
    private const string Secret = "ana0123456789abcdefghijklmnopqrstuvw";

    private readonly WebApplication _app;

    private OperatorRouteProgram(WebApplication app, int port, ListLoggerProvider logs)
    {
        _app = app;
        Logs = logs;
        Client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
    }

    /// <summary>A client of the operator listener, with the credential of the operator ana.</summary>
    public HttpClient Client { get; }

    /// <summary>What the program logged.</summary>
    public ListLoggerProvider Logs { get; }

    public static async Task<OperatorRouteProgram> Start(string channels)
    {
        for (var attempt = 1; ; attempt++)
        {
            var operatorPort = FreePort();
            var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ASPNETCORE_URLS"] = $"http://127.0.0.1:{FreePort()}",
                ["Operator:Url"] = $"http://127.0.0.1:{operatorPort}",
                ["Operator:Credentials:ana"] = Secret,
                ["ConnectionStrings:Channels"] = channels,
            });
            var logs = new ListLoggerProvider();
            builder.Logging.AddProvider(logs);
            builder.WebHost.UseKestrelCore().UseUrls(builder.Configuration["ASPNETCORE_URLS"]!);
            builder.Services.AddRoutingCore();
            builder.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
            builder.Services.AddChannelsStore(builder.Configuration);
            builder.Services.AddChannelsCredentials();
            builder.AddOperatorFrame(OperatorRoutes.Table);
            var app = builder.Build();
            app.MapOperatorFrame();
            try
            {
                await app.StartAsync();
                return new OperatorRouteProgram(app, operatorPort, logs);
            }
            catch (IOException) when (attempt < 5)
            {
                await app.DisposeAsync();
            }
        }
    }

    /// <summary>Sends a body to a path, and gives back the status, the outcome when there is one, and the whole body.</summary>
    public async Task<(HttpStatusCode Status, string? Outcome, string Body)> Post(string path, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await Client.PostAsync(path, content);
        return await Read(response);
    }

    /// <summary>Reads a path, and gives back the same.</summary>
    public async Task<(HttpStatusCode Status, string? Outcome, string Body)> Get(string path)
    {
        using var response = await Client.GetAsync(path);
        return await Read(response);
    }

    private static async Task<(HttpStatusCode Status, string? Outcome, string Body)> Read(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(text);
        return (response.StatusCode, body.RootElement.TryGetProperty("outcome", out var outcome) ? outcome.GetString() : null, text);
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
    }

    private static int FreePort()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
