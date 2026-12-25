using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using MyBank.Hosts.Tests.Support;
using MyBank.SchemaApplicator;
using MyBank.Testing;
using MyBank.TestSupport.Otlp;

namespace MyBank.Hosts.Tests;

/// <summary>
/// SK3 R10 to R14: each host, started as a process of its own with no AppHost, starts only when the start-up check
/// passes, serves its two health checks, and stops when asked. bank-api also serves the contract paths (CH1 R13,
/// R14). Every test runs for both hosts.
/// </summary>
[TestFixture("bank-api")]
[TestFixture("bank-worker")]
public sealed class HostTests(string host)
{
    private const string Nowhere = "nowhere.invalid";

    private static readonly Script More =
        new($"{ScriptSet.Carried.Count + 1:D4}_one_more.sql", Encoding.UTF8.GetBytes("-- owner: database\nCREATE TABLE dbo.OneMore (Id int NOT NULL);\n"));

    [Test]
    public async Task A_host_that_starts_listens_answers_both_health_checks_and_says_the_journal_matches()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var process = Start(Variables(database));

        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        using var health = await process.HealthOnceItAnswers(HttpStatusCode.OK);
        using var alive = await process.Client.GetAsync("/alive");

        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK), process.Output);
        Assert.That(await CheckNames(health), Is.EqualTo(new[] { "database:core", "database:channels", "database:payments", "core:business-date", "core:books", "core:eod", "channels:feeds", "payments:waiting" }));
        Assert.That(await health.Content.ReadAsStringAsync(), Does.Contain("""{"name":"core:business-date","status":"healthy","state":"none"},{"name":"core:books","status":"healthy","books":"notProved"},{"name":"core:eod","status":"healthy","run":"none"},{"name":"channels:feeds","status":"healthy","feeds":"0","stopped":"0","unchecked":"0"},{"name":"payments:waiting","status":"healthy","instructions":"0","recalls":"0","clearingBookings":"0"}"""));
        Assert.That(alive.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(process.Output, Does.Contain("schema journal matches").IgnoreCase);
        Assert.That(process.Output, Does.Contain($"{ScriptSet.Carried.Count} script"));
        AssertNoSecrets(process, database);
    }

    [Test]
    public async Task The_root_answers_404_with_no_body()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var process = Start(Variables(database));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        using var root = await process.Client.GetAsync("/");

        Assert.That(root.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await root.Content.ReadAsByteArrayAsync(), Is.Empty);
    }

    [Test]
    public async Task A_contract_path_is_answered_by_bank_api_alone()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var process = Start(Variables(database));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        using var accounts = await process.Client.GetAsync("/v1/accounts");

        if (host == "bank-api")
        {
            Assert.That(accounts.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(accounts.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
            using var body = JsonDocument.Parse(await accounts.Content.ReadAsStringAsync());
            Assert.That(body.RootElement.GetProperty("kind").GetString(), Is.EqualTo("unauthenticated"));
        }
        else
        {
            Assert.That(accounts.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(await accounts.Content.ReadAsByteArrayAsync(), Is.Empty);
        }
    }

    [Test]
    public async Task Sent_SIGTERM_a_host_exits_with_0()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var process = Start(Variables(database));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        process.Terminate();

        Assert.That(await process.WaitForExit(), Is.EqualTo(0), process.Output);
        AssertNoSecrets(process, database);
    }

    [Test]
    public async Task A_host_sends_its_log_records_under_its_name()
    {
        await using var database = await TestRun.FreshDatabase();
        using var receiver = OtlpReceiver.Start();
        var variables = Variables(database);
        variables["OTEL_EXPORTER_OTLP_ENDPOINT"] = receiver.Endpoint.ToString();
        variables["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf";
        await using var process = Start(variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        process.Terminate();
        Assert.That(await process.WaitForExit(), Is.EqualTo(0), process.Output);

        Assert.That(receiver.Logs, Is.Not.Empty);
        Assert.That(receiver.Logs.Select(record => record.ServiceName).Distinct(), Is.EqualTo(new[] { host }));
    }

    [Test]
    public async Task With_a_journal_that_is_ahead_the_host_exits_with_1_names_the_script_and_never_answers()
    {
        await using var database = await TestRun.FreshDatabase();
        await Applying.RunAsync(database.Owner, new ScriptSet([.. ScriptSet.Carried, More]), Logins.Real, TimeProvider.System);
        await using var process = Start(Variables(database));

        var exitCode = await process.WaitForExit();

        Assert.That(exitCode, Is.EqualTo(1), process.Output);
        Assert.That(process.Output, Does.Contain(More.FileName));
        Assert.That(process.Output, Does.Contain("did not start"));
        Assert.That(process.EverAnswered, Is.False);
        AssertNoSecrets(process, database);
    }

    [Test]
    public async Task With_a_changed_script_the_host_exits_with_1_and_names_the_script()
    {
        await using var database = await TestRun.FreshDatabase();
        await Execute(database.Owner, "UPDATE dbo.SchemaJournal SET Hash = 0x" + new string('0', 64) + " WHERE Number = 1");
        await using var process = Start(Variables(database));

        Assert.That(await process.WaitForExit(), Is.EqualTo(1), process.Output);
        Assert.That(process.Output, Does.Contain(ScriptSet.Carried[0].FileName));
        AssertNoSecrets(process, database);
    }

    [Test]
    public async Task On_a_database_with_nothing_applied_the_host_exits_with_1()
    {
        await using var database = await TestRun.FreshDatabase(empty: true);
        await using var process = Start(Variables(database));

        Assert.That(await process.WaitForExit(), Is.EqualTo(1), process.Output);
        Assert.That(process.Output, Does.Contain("did not start"));
        AssertNoSecrets(process, database);
    }

    [Test]
    public async Task With_a_server_that_does_not_answer_the_host_exits_with_1()
    {
        var port = HostProcess.FreeLoopbackPort();
        await using var process = Start(Variables(
            At($"tcp:127.0.0.1,{port}", "mybank_core"),
            At($"tcp:127.0.0.1,{port}", "mybank_channels"),
            At($"tcp:127.0.0.1,{port}", "mybank_payments")));

        Assert.That(await process.WaitForExit(), Is.EqualTo(1), process.Output);
        Assert.That(process.Output, Does.Not.Contain("NotARealPassword1"));
    }

    [Test]
    public async Task Without_the_payments_connection_string_the_host_exits_with_2_and_names_the_variable()
    {
        var variables = NowhereVariables();
        variables.Remove("ConnectionStrings__Payments");
        await using var process = Start(variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.Output, Does.Contain("ConnectionStrings__Payments"));
        Assert.That(process.Output, Does.Contain("did not start"));
        Assert.That(process.Output, Does.Not.Contain("NotARealPassword1").And.Not.Contain(Nowhere));
    }

    [Test]
    public async Task With_the_owners_connection_string_as_well_the_host_exits_with_2_and_names_the_variable()
    {
        var variables = NowhereVariables();
        variables["ConnectionStrings__Owner"] = At(Nowhere, "mybank_owner");
        await using var process = Start(variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.Output, Does.Contain("ConnectionStrings__Owner"));
        Assert.That(process.Output, Does.Not.Contain("NotARealPassword1").And.Not.Contain(Nowhere));
    }

    [Test]
    public async Task Given_a_port_that_is_in_use_the_host_exits_with_1()
    {
        await using var database = await TestRun.FreshDatabase();
        using var occupant = new TcpListener(IPAddress.Loopback, 0);
        occupant.Start();
        var port = ((IPEndPoint)occupant.LocalEndpoint).Port;
        await using var process = HostProcess.Start(host, port, Variables(database));

        Assert.That(await process.WaitForExit(), Is.EqualTo(1), process.Output);
        AssertNoSecrets(process, database);
    }

    [Test]
    public async Task Given_a_log_level_it_cannot_read_the_host_exits_with_1_and_says_it_did_not_start()
    {
        var variables = NowhereVariables();
        variables["Logging__LogLevel__Default"] = "Loud";
        await using var process = Start(variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(1), process.Output);
        Assert.That(process.Output, Does.Contain("did not start"));
        Assert.That(process.Output, Does.Not.Contain("NotARealPassword1").And.Not.Contain(Nowhere));
    }

    [Test]
    public async Task When_the_database_goes_away_health_answers_503_with_every_check_unhealthy_and_alive_200()
    {
        var database = await TestRun.FreshDatabase();
        await using var process = Start(Variables(database));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        await database.DisposeAsync();
        using var health = await process.Client.GetAsync("/health");
        using var alive = await process.Client.GetAsync("/alive");

        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        using var body = JsonDocument.Parse(await health.Content.ReadAsStringAsync());
        Assert.That(
            body.RootElement.GetProperty("checks").EnumerateArray().Select(check => check.GetProperty("status").GetString()),
            Is.EqualTo(Enumerable.Repeat("unhealthy", 8)));
        Assert.That(alive.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        AssertNoSecrets(process, database);
    }

    [Test]
    public async Task With_a_stopped_feed_health_answers_200_and_the_whole_is_degraded()
    {
        await using var database = await TestRun.FreshDatabase();
        await Execute(
            database.Channels,
            "INSERT INTO channels.Feed (AccountNumber, Currency, StartedAt, StartedBy, LastSequenceNumber, LastStatementBalance, ServingLimit, StoppedSince, StopReason) " +
            "VALUES (N'99-0001-0000045-000', 'NZD', '2026-12-22T00:00:00+00:00', N'test', 0, 0, 0, '2026-12-22T00:00:00+00:00', N'balanceDiffers')");
        await using var process = Start(Variables(database));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        using var health = await process.HealthOnceItAnswers(HttpStatusCode.OK);

        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK), process.Output);
        using var body = JsonDocument.Parse(await health.Content.ReadAsStringAsync());
        Assert.That(body.RootElement.GetProperty("status").GetString(), Is.EqualTo("degraded"));
        var feeds = body.RootElement.GetProperty("checks").EnumerateArray().Single(check => check.GetProperty("name").GetString() == "channels:feeds");
        Assert.That(feeds.GetProperty("status").GetString(), Is.EqualTo("degraded"));
    }

    private HostProcess Start(IReadOnlyDictionary<string, string> variables) =>
        HostProcess.Start(host, HostProcess.FreeLoopbackPort(), variables);

    private static Dictionary<string, string> Variables(TestDatabase database) =>
        Variables(database.Core, database.Channels, database.Payments);

    private static Dictionary<string, string> Variables(string core, string channels, string payments) => new()
    {
        ["ConnectionStrings__Core"] = core,
        ["ConnectionStrings__Channels"] = channels,
        ["ConnectionStrings__Payments"] = payments,
        ["Bank__TimeZone"] = Support.Variables.TimeZone,
    };

    private static Dictionary<string, string> NowhereVariables() =>
        Variables(At(Nowhere, "mybank_core"), At(Nowhere, "mybank_channels"), At(Nowhere, "mybank_payments"));

    private static string At(string server, string login) => new SqlConnectionStringBuilder
    {
        DataSource = server,
        InitialCatalog = "MyBank",
        UserID = login,
        Password = "NotARealPassword1",
        ConnectTimeout = 3,
        TrustServerCertificate = true,
    }.ConnectionString;

    private static async Task<IReadOnlyList<string>> CheckNames(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return [.. body.RootElement.GetProperty("checks").EnumerateArray().Select(check => check.GetProperty("name").GetString()!)];
    }

    private static async Task Execute(string connectionString, string statement)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>What the process wrote holds no password and no connection string.</summary>
    private static void AssertNoSecrets(HostProcess process, TestDatabase database)
    {
        foreach (var connectionString in new[] { database.Owner, database.Core, database.Channels, database.Payments })
        {
            var password = new SqlConnectionStringBuilder(connectionString).Password;
            Assert.That(process.Output, Does.Not.Contain(password).And.Not.Contain(connectionString));
        }
    }
}
