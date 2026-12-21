using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Tests.Support;
using MyBank.Platform.Operator;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R62: POST /operator/channels/feeds, with the table of Channels in the operator frame and a test database.</summary>
public class StartFeedRouteTests
{
    private const string Secret = "ana0123456789abcdefghijklmnopqrstuvw";

    [Test]
    public async Task A_feed_is_started_under_the_name_of_the_credential_and_a_repeat_is_already_started()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await RouteProgram.Start(database.Channels);
        var account = Account();

        var first = await program.Post(account, "NZD");
        var again = await program.Post(account, "NZD");

        Assert.That(first, Is.EqualTo((HttpStatusCode.OK, "started")));
        Assert.That(again, Is.EqualTo((HttpStatusCode.OK, "alreadyStarted")));
        var feed = await Feed(database.Channels, account);
        Assert.That(feed!.StartedBy, Is.EqualTo("ana"));
        await using var context = Contexts(database.Channels).Create();
        Assert.That(context.Feeds.Count(row => row.AccountNumber == account), Is.EqualTo(1));
    }

    [Test]
    public async Task The_same_account_in_another_currency_is_currency_differs()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await RouteProgram.Start(database.Channels);
        var account = Account();
        await program.Post(account, "NZD");

        Assert.That(await program.Post(account, "USD"), Is.EqualTo((HttpStatusCode.OK, "currencyDiffers")));
    }

    [TestCase("9900010000045000", "NZD", "accountNumber")]
    [TestCase(null, "XXX", "currency")]
    [TestCase(null, "nzd", "currency")]
    public async Task A_value_outside_its_form_answers_400_with_a_detail_that_names_the_field(string? account, string currency, string field)
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await RouteProgram.Start(database.Channels);
        account ??= Account();

        using var response = await program.Client.PostAsync("/operator/channels/feeds", Body(account, currency));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("kind").GetString(), Is.EqualTo("invalidRequest"));
        Assert.That(body.RootElement.GetProperty("detail").GetString(), Does.Contain($"'{field}'"));
        Assert.That(await Feed(database.Channels, account), Is.Null);
    }

    [Test]
    public async Task With_no_good_credential_it_answers_401_and_starts_no_feed()
    {
        var database = await TestRun.SharedDatabase();
        await using var program = await RouteProgram.Start(database.Channels);
        var account = Account();
        program.Client.DefaultRequestHeaders.Authorization = null;

        using var response = await program.Client.PostAsync("/operator/channels/feeds", Body(account, "NZD"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await Feed(database.Channels, account), Is.Null);
    }

    private static StringContent Body(string account, string currency) =>
        new($"{{\"accountNumber\": \"{account}\", \"currency\": \"{currency}\"}}", Encoding.UTF8, "application/json");

    /// <summary>A small program with the operator frame, the table of Channels, and the channel store.</summary>
    private sealed class RouteProgram : IAsyncDisposable
    {
        private readonly WebApplication _app;

        private RouteProgram(WebApplication app, int port)
        {
            _app = app;
            Client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
        }

        public HttpClient Client { get; }

        public static async Task<RouteProgram> Start(string channels)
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
                builder.WebHost.UseKestrelCore().UseUrls(builder.Configuration["ASPNETCORE_URLS"]!);
                builder.Services.AddRoutingCore();
                builder.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
                builder.Services.AddChannelsStore(builder.Configuration);
                builder.AddOperatorFrame(OperatorRoutes.Table);
                var app = builder.Build();
                app.MapOperatorFrame();
                try
                {
                    await app.StartAsync();
                    return new RouteProgram(app, operatorPort);
                }
                catch (IOException) when (attempt < 5)
                {
                    await app.DisposeAsync();
                }
            }
        }

        public async Task<(HttpStatusCode Status, string? Outcome)> Post(string account, string currency)
        {
            using var response = await Client.PostAsync("/operator/channels/feeds", Body(account, currency));
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return (response.StatusCode, body.RootElement.TryGetProperty("outcome", out var outcome) ? outcome.GetString() : null);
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
}
