using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Data.SqlClient;
using MyBank.Channels.Tests.Support;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>
/// CH2 R54 to R56, and the changes they make to SK3 R14 and CH1 R14 and R20: bank-api with its operator listener beside
/// the address of the outward contract, each answering only its own paths, and its two sets of credentials apart.
/// </summary>
public sealed class OperatorListenerTests
{
    private const string OperatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";

    [Test]
    public async Task At_the_operator_listener_a_contract_path_answers_404_with_no_body_and_health_answers_at_both_addresses()
    {
        var database = await TestRun.SharedDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), Variables(database, operatorPort));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        using var listener = Client(operatorPort, OperatorSecret);

        using var accounts = await listener.GetAsync("/v1/accounts");
        Assert.That(accounts.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await accounts.Content.ReadAsByteArrayAsync(), Is.Empty);
        Assert.That(accounts.Headers.Contains("MyBank-Contract-Version"), Is.False);

        using var operatorHealth = await process.HealthOnceItAnswers(HttpStatusCode.OK, listener);
        using var contractHealth = await process.HealthOnceItAnswers(HttpStatusCode.OK);
        Assert.That(operatorHealth.StatusCode, Is.EqualTo(HttpStatusCode.OK), process.Output);
        Assert.That(contractHealth.StatusCode, Is.EqualTo(HttpStatusCode.OK), process.Output);
    }

    [Test]
    public async Task At_the_operator_listener_the_route_starts_a_feed()
    {
        var database = await TestRun.SharedDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), Variables(database, operatorPort));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        using var listener = Client(operatorPort, OperatorSecret);
        var account = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"95-0001-{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000000):D7}-000");

        using var response = await listener.PostAsync("/operator/channels/feeds", Body(account));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("{\"outcome\":\"started\"}"));
    }

    /// <summary>CH11 R13 and R14, over a connection of the test's own: an HTTP client may write a path and a method anew.</summary>
    [Test]
    public async Task At_the_operator_listener_a_path_is_matched_whole_and_a_method_exactly()
    {
        var database = await TestRun.SharedDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), Variables(database, operatorPort));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        var listener = new Uri($"http://127.0.0.1:{operatorPort}");

        var slash = await RawRequest.Send(listener, "GET", "/operator/channels/feeds/", $"Authorization: Bearer {OperatorSecret}");
        var small = await RawRequest.Send(listener, "get", "/operator/channels/feeds", $"Authorization: Bearer {OperatorSecret}");
        var plain = await RawRequest.Send(listener, "GET", "/operator/channels/feeds", $"Authorization: Bearer {OperatorSecret}");

        Assert.That((slash.Status, small.Status, plain.Status), Is.EqualTo((404, 405, 200)), process.Output);
    }

    [TestCase("/operator/channels/feeds")]
    [TestCase("/operator/channels/corporate-customers")]
    [TestCase("/operator/channels/corporate-customers/harbour-traders/accounts")]
    [TestCase("/operator/payments/inward-payments")]
    [TestCase("/operator/payments/returned-outward-payments")]
    [TestCase("/operator/payments/recalls")]
    [TestCase("/operator/payments/settlement-windows")]
    [TestCase("/operator/payments/settlement-windows/1")]
    [TestCase("/operator/channels/withdrawn-feeds")]
    [TestCase("/operator/channels/corporate-customers/harbour-traders/withdrawn-accounts")]
    [TestCase("/operator/channels/confirmed-business-dates")]
    [TestCase("/operator/payments/waiting-work")]
    [TestCase("/operator/payments/refused-credits")]
    [TestCase("/operator/payments/inward-payments/7c1e9a4b2d6f4c08b5a3e1f09d8c7b6a")]
    public async Task At_the_contract_address_an_operator_path_answers_404_with_no_body(string path)
    {
        var database = await TestRun.SharedDatabase();
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), Variables(database, HostProcess.FreeLoopbackPort()));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        process.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", OperatorSecret);

        using var response = await process.Client.PostAsync(path, Body());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
    }

    /// <summary>CH7 R22: each frame knows its own set of credentials and no other.</summary>
    [Test]
    public async Task The_credential_of_a_corporate_customer_opens_no_operator_route_and_an_operator_credential_no_contract_route()
    {
        await using var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, "99-0001-0000045-000", "NZD");
        await Feeds.Give(database, "99-0001-0000045-000", "harbour-traders");
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), Variables(database, operatorPort));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        using var listener = Client(operatorPort, OperatorSecret);
        var secret = await process.LetIn(listener, "harbour-traders");
        using var customerAtListener = Client(operatorPort, secret);

        using var feeds = await customerAtListener.PostAsync("/operator/channels/feeds", Body());
        using var good = await process.Client.GetAsync("/v1/accounts/99-0001-0000045-000/entries");
        process.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", OperatorSecret);
        using var bad = await process.Client.GetAsync("/v1/accounts");

        Assert.That((feeds.StatusCode, good.StatusCode, bad.StatusCode), Is.EqualTo((HttpStatusCode.Unauthorized, HttpStatusCode.OK, HttpStatusCode.Unauthorized)));
        Assert.That(process.Output, Does.Not.Contain(secret).And.Not.Contain(OperatorSecret));
    }

    [Test]
    public async Task An_operator_listener_at_the_port_of_the_contract_stops_bank_api_with_2()
    {
        var port = HostProcess.FreeLoopbackPort();
        await using var process = HostProcess.Start("bank-api", port, NowhereVariables(port));

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.Output, Does.Contain("Operator__Url"));
    }

    [Test]
    public async Task An_operator_with_the_name_of_EOD_stops_bank_api_with_2()
    {
        var variables = NowhereVariables(HostProcess.FreeLoopbackPort());
        variables["Operator__Credentials__eod"] = "eod0123456789abcdefghijklmnopqrstuvw";
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.Output, Does.Contain("Operator__Credentials__eod").And.Not.Contain("eod0123456789"));
    }

    [Test]
    public async Task With_no_operator_listener_bank_api_starts_says_so_and_serves_no_operator_route()
    {
        var database = await TestRun.SharedDatabase();
        var variables = Variables(database, operatorPort: null);
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        process.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", OperatorSecret);

        using var response = await process.Client.PostAsync("/operator/channels/feeds", Body());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
        Assert.That(Lines(process, "info:"), Has.Exactly(1).Contains("no operator route"), process.Output);
    }

    [Test]
    public async Task With_an_operator_listener_and_no_operator_credential_bank_api_starts_warns_and_answers_401()
    {
        var database = await TestRun.SharedDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        var variables = Variables(database, operatorPort);
        variables.Remove("Operator__Credentials__ana");
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        using var listener = Client(operatorPort, OperatorSecret);

        using var response = await listener.PostAsync("/operator/channels/feeds", Body());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(Lines(process, "warn:"), Has.Exactly(1).Contains("operator credential"), process.Output);
    }

    [Test]
    public async Task Bank_worker_serves_no_operator_route_and_listens_at_no_operator_listener()
    {
        var database = await TestRun.SharedDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), Variables(database, operatorPort));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        process.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", OperatorSecret);

        using var response = await process.Client.PostAsync("/operator/channels/feeds", Body());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
        using var listener = Client(operatorPort, OperatorSecret);
        Assert.That(() => listener.GetAsync("/health"), Throws.InstanceOf<HttpRequestException>());
    }

    internal static Dictionary<string, string> Variables(TestDatabase database, int? operatorPort)
    {
        var variables = new Dictionary<string, string>
        {
            ["ConnectionStrings__Core"] = database.Core,
            ["ConnectionStrings__Channels"] = database.Channels,
            ["ConnectionStrings__Payments"] = database.Payments,
            ["Bank__TimeZone"] = Support.Variables.TimeZone,
            ["Operator__Credentials__ana"] = OperatorSecret,
        };
        if (operatorPort is not null)
        {
            variables["Operator__Url"] = $"http://127.0.0.1:{operatorPort}";
        }

        return variables;
    }

    internal static HttpClient Client(int port, string secret)
    {
        var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}"), Timeout = HostProcess.RequestLimit };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        return client;
    }

    internal static StringContent Body(string account = "99-0001-0000045-000") =>
        new($"{{\"accountNumber\": \"{account}\", \"currency\": \"NZD\"}}", Encoding.UTF8, "application/json");

    private static Dictionary<string, string> NowhereVariables(int operatorPort) => new()
    {
        ["ConnectionStrings__Core"] = Nowhere("mybank_core"),
        ["ConnectionStrings__Channels"] = Nowhere("mybank_channels"),
        ["ConnectionStrings__Payments"] = Nowhere("mybank_payments"),
        ["Bank__TimeZone"] = Support.Variables.TimeZone,
        ["Operator__Credentials__ana"] = OperatorSecret,
        ["Operator__Url"] = $"http://127.0.0.1:{operatorPort}",
    };

    private static List<string> Lines(HostProcess process, string level) =>
        [.. process.Output.Split('\n').Where(line => line.Contains(level, StringComparison.Ordinal))];

    private static string Nowhere(string login) => new SqlConnectionStringBuilder
    {
        DataSource = "nowhere.invalid",
        InitialCatalog = "MyBank",
        UserID = login,
        Password = "NotARealPassword1",
        ConnectTimeout = 3,
        TrustServerCertificate = true,
    }.ConnectionString;
}
