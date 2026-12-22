using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Data.SqlClient;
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
    private const string StandInSecret = "local0123456789abcdefghijklmnopqrstuv";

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

    [TestCase("/operator/channels/feeds")]
    [TestCase("/operator/channels/corporate-customers")]
    [TestCase("/operator/channels/corporate-customers/harbour-traders/accounts")]
    [TestCase("/operator/payments/inward-payments")]
    [TestCase("/operator/payments/returned-outward-payments")]
    [TestCase("/operator/payments/recalls")]
    [TestCase("/operator/payments/settlement-windows")]
    [TestCase("/operator/payments/settlement-windows/1")]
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

    [Test]
    public async Task A_stand_in_credential_opens_no_operator_route_and_an_operator_credential_no_contract_route()
    {
        var database = await TestRun.SharedDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), Variables(database, operatorPort));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        using var standInAtListener = Client(operatorPort, StandInSecret);
        process.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", OperatorSecret);

        using var feeds = await standInAtListener.PostAsync("/operator/channels/feeds", Body());
        using var accounts = await process.Client.GetAsync("/v1/accounts");

        Assert.That(feeds.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(accounts.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task One_secret_as_a_stand_in_and_an_operator_credential_stops_bank_api_with_2()
    {
        var variables = NowhereVariables(HostProcess.FreeLoopbackPort());
        variables["Operator__Credentials__ana"] = StandInSecret;
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.Output, Does.Contain("Channels__StandInCredentials__local").And.Contain("Operator__Credentials__ana"));
        Assert.That(process.Output, Does.Not.Contain(StandInSecret));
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
            ["Channels__StandInCredentials__local"] = StandInSecret,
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
        ["Channels__StandInCredentials__local"] = StandInSecret,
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
