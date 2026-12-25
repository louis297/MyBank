using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Core.Accounts;
using MyBank.Core.Interest.Reads;
using MyBank.Core.Ledger;
using MyBank.Core.Products;
using MyBank.Platform.Operator;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>A small program with the operator frame, the table of Core.Interest, and what a host composes of it after the ledger, the products and the accounts, over the store of the test.</summary>
public sealed class OperatorRouteProgram : IAsyncDisposable
{
    private const string Secret = "ana0123456789abcdefghijklmnopqrstuvw";

    private readonly WebApplication _app;

    private OperatorRouteProgram(WebApplication app, int port)
    {
        _app = app;
        Client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
    }

    /// <summary>A client of the operator listener, with the credential of the operator ana.</summary>
    public HttpClient Client { get; }

    public static async Task<OperatorRouteProgram> Start(string core, TimeProvider time)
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
                ["ConnectionStrings:Core"] = core,
                ["Bank:TimeZone"] = "Pacific/Auckland",
            });
            builder.WebHost.UseKestrelCore().UseUrls(builder.Configuration["ASPNETCORE_URLS"]!);
            builder.Services.AddRoutingCore();
            builder.Services.AddSingleton(time);
            builder.Services.AddLedger(builder.Configuration);
            builder.Services.AddProducts(builder.Configuration);
            builder.Services.AddAccounts(builder.Configuration);
            builder.Services.AddAccountRestraints();
            builder.Services.AddMetrics();
            builder.Services.AddInterest(builder.Configuration);
            builder.Services.AddInterestReads();
            builder.Services.AddSingleton<InterestAdjustmentsReading>().AddSingleton<AdjustedDaysReading>().AddSingleton<InterestWriteOffsReading>();
            builder.Services.AddInterestOperatorUseCases();
            builder.AddOperatorFrame(OperatorRoutes.Table);
            var app = builder.Build();
            app.MapOperatorFrame();
            try
            {
                await app.StartAsync();
                return new OperatorRouteProgram(app, operatorPort);
            }
            catch (IOException) when (attempt < 5)
            {
                await app.DisposeAsync();
            }
        }
    }

    /// <summary>Sends a body to a path, and gives back the status and the whole body.</summary>
    public async Task<(HttpStatusCode Status, string Body)> Post(string path, string json)
    {
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await Client.PostAsync(path, content);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    public async Task<(HttpStatusCode Status, string Body)> Get(string path)
    {
        using var response = await Client.GetAsync(path);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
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
