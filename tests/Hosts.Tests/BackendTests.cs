using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Hosts.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using MyBank.TestSupport.Otlp;

namespace MyBank.Hosts.Tests;

/// <summary>CH9 R4, CH7 R26 and R29, and MG1 R6, R7 and R21: a host with Fineract as its backend, which is a stand-in, and one with the new core.</summary>
[TestFixture("bank-api")]
[TestFixture("bank-worker")]
public sealed partial class BackendTests(string host)
{
    [Test]
    public async Task A_host_with_a_backend_starts_and_says_which_and_where()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), Variables.Of(database).WithFineract(standIn));

        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        Assert.That(
            process.Output.Split('\n'),
            Has.Exactly(1).Contains("info:").And.Contains("fineract").And.Contains(standIn.BaseAddress.AbsoluteUri), process.Output);
        Assert.That(process.Output, Does.Not.Contain("no backend"));
        Assert.That(process.Output, Does.Not.Contain(Variables.FineractPassword));
    }

    [Test]
    public async Task A_host_whose_Fineract_is_not_there_starts_and_answers_200_with_the_check_degraded()
    {
        await using var database = await TestRun.FreshDatabase();
        var nowhere = $"http://127.0.0.1:{HostProcess.FreeLoopbackPort()}/fineract-provider/api/v1";
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), Watching(database).WithFineract(nowhere));

        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        var (status, body) = await process.HealthOnce(health => IsBackend("degraded", null)(health) && health.GetRawText().Contains("unreachableSince", StringComparison.Ordinal));

        Assert.That((status, Backend(body)), Is.EqualTo((HttpStatusCode.OK, "{\"name\":\"channels:backend\",\"status\":\"degraded\",\"backend\":\"fineract\",\"unreachableSinceDateTime\":\"at\"}")), process.Output);
    }

    [Test]
    public async Task The_check_of_the_backend_has_Fineracts_business_date_and_follows_it_while_the_host_runs()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), Watching(database).WithFineract(standIn));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        var (status, body) = await process.HealthOnce(IsBackend("healthy", "2026-12-06"));
        Assert.That((status, Backend(body)), Is.EqualTo((HttpStatusCode.OK, "{\"name\":\"channels:backend\",\"status\":\"healthy\",\"backend\":\"fineract\",\"businessDate\":\"2026-12-06\",\"answeredDateTime\":\"at\"}")), process.Output);

        standIn.BusinessDate = new DateOnly(2026, 12, 7);
        (_, body) = await process.HealthOnce(IsBackend("healthy", "2026-12-07"));

        Assert.That(Backend(body), Does.Contain("\"2026-12-07\""), process.Output);
        Assert.That(process.Output.Split('\n'), Has.Exactly(1).Contains("2026-12-06").And.Contains("2026-12-07"));
    }

    [Test]
    public async Task While_Fineract_is_away_health_is_degraded_with_200_and_the_last_date_and_healthy_again_after()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), Watching(database).WithFineract(standIn));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        var (_, before) = await process.HealthOnce(IsBackend("healthy", "2026-12-06"));
        Assert.That(Backend(before), Does.Contain("\"healthy\""), process.Output);

        standIn.GoAway();
        var (status, away) = await process.HealthOnce(IsBackend("degraded", "2026-12-06"));
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(away, Does.StartWith("{\"status\":\"degraded\""), process.Output);
        Assert.That(Backend(away), Is.EqualTo("{\"name\":\"channels:backend\",\"status\":\"degraded\",\"backend\":\"fineract\",\"businessDate\":\"2026-12-06\",\"answeredDateTime\":\"at\",\"unreachableSinceDateTime\":\"at\"}"));

        standIn.ComeBack();
        var (_, back) = await process.HealthOnce(IsBackend("healthy", "2026-12-06"));
        Assert.That(Backend(back), Does.Contain("\"healthy\"").And.Not.Contain("unreachableSince"), process.Output);
    }

    /// <summary>MG1 R7 and R21: no condition for a host to start, and the check follows the core.</summary>
    [Test]
    public async Task A_host_with_the_new_core_starts_before_the_core_has_a_date_and_the_check_has_the_cores_date_once_it_has()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), Watching(database).WithTheNewCore(("NZD", "1010-NZD")));

        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        var (status, body) = await process.HealthOnce(IsBackend("degraded", null));
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Backend(body), Does.StartWith("{\"name\":\"channels:backend\",\"status\":\"degraded\",\"backend\":\"newcore\""), process.Output);

        await new FirstBusinessDateSetting(LedgerStore.Transactions(database.Core), FirstBusinessDate.Zone, TimeProvider.System, NullLogger<FirstBusinessDateSetting>.Instance)
            .Set(BusinessDate.Of(2027, 3, 1), CalendarMode.FastForward, "a-test", CancellationToken.None);
        (status, body) = await process.HealthOnce(IsBackend("healthy", "2027-03-01"));

        Assert.That((status, Backend(body)), Is.EqualTo((HttpStatusCode.OK, "{\"name\":\"channels:backend\",\"status\":\"healthy\",\"backend\":\"newcore\",\"businessDate\":\"2027-03-01\",\"answeredDateTime\":\"at\"}")), process.Output);
        Assert.That(process.Output.Split('\n'), Has.Exactly(1).Contains($"{host} has the backend newcore").And.Contains("1010-NZD for NZD"), process.Output);
        Assert.That(process.Output, Does.Not.Contain("There is no backend"));
    }

    /// <summary>CH7 R29: intake reports each feed, and so bank-worker does and bank-api does not.</summary>
    [Test]
    public async Task Bank_worker_alone_sends_the_two_gauges_of_a_feed_with_its_account_number()
    {
        const string number = "99-0001-0000002-000";
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        account.Deposit(100m);
        await Feeds.Start(database, number, "NZD");
        using var receiver = OtlpReceiver.Start();
        var variables = Watching(database).WithFineract(standIn);
        variables["Channels__Intake__Interval"] = "00:00:01";
        variables["OTEL_EXPORTER_OTLP_ENDPOINT"] = receiver.Endpoint.ToString();
        variables["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/protobuf";
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        await process.HealthOnce(IsBackend("healthy", "2026-12-06"));
        if (host == "bank-worker")
        {
            // The second run begins after the first has reported.
            await Feeds.Once(database, feeds => feeds[0].Limit == 1);
            account.Deposit(1m);
            await Feeds.Once(database, feeds => feeds[0].Limit == 2);
        }

        // A host sends the metrics it still holds when it stops.
        process.Terminate();
        Assert.That(await process.WaitForExit(), Is.EqualTo(0), process.Output);

        Assert.That(receiver.Metrics.Select(metric => metric.Name), Does.Contain("mybank.channels.backend.reachable"), "the host sent its metrics");
        var feeds = receiver.Metrics
            .Where(metric => metric.Name.StartsWith("mybank.channels.feed.", StringComparison.Ordinal))
            .Select(metric => (metric.Name, metric.Attributes.GetValueOrDefault("account")))
            .Distinct();
        Assert.That(feeds, Is.EquivalentTo(host == "bank-worker"
            ? new[] { ("mybank.channels.feed.stopped", number), ("mybank.channels.feed.last_agreed_check.age", number) }
            : []));
    }

    private static Dictionary<string, string> Watching(TestDatabase database)
    {
        var variables = Variables.Of(database);
        variables["Channels__BackendWatch__Interval"] = "00:00:01";
        return variables;
    }

    /// <summary>The checks of a host that has a backend, in their order.</summary>
    private const string InOrder =
        "database:core, database:channels, database:payments, core:business-date, core:books, core:eod, channels:feeds, channels:backend, payments:waiting";

    /// <summary>The backend's check has this status and this date, or no date.</summary>
    private static Func<JsonElement, bool> IsBackend(string status, string? date) => health => health.GetProperty("checks").EnumerateArray().Any(
        check => check.GetProperty("name").GetString() == "channels:backend"
            && check.GetProperty("status").GetString() == status
            && (check.TryGetProperty("businessDate", out var given) ? given.GetString() : null) == date);

    /// <summary>The backend's check, with every instant in it written as "at", or the names of the checks when they are not as they should be.</summary>
    private static string Backend(string health)
    {
        using var body = JsonDocument.Parse(health);
        var checks = body.RootElement.GetProperty("checks").EnumerateArray().ToDictionary(check => check.GetProperty("name").GetString()!, check => check.GetRawText());
        var names = string.Join(", ", body.RootElement.GetProperty("checks").EnumerateArray().Select(check => check.GetProperty("name").GetString()));
        return names == InOrder ? Instant().Replace(checks["channels:backend"], "\"at\"") : names;
    }

    [GeneratedRegex("\"[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z\"")]
    private static partial Regex Instant();
}

/// <summary>CH9 R4 and R25: intake of bank-worker with Fineract behind it, end to end.</summary>
public sealed class IntakeFromFineractTests
{
    [Test]
    public async Task The_feed_of_an_account_is_filled_from_Fineract_and_only_reads_were_sent()
    {
        const string number = "99-0001-0000002-000";
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        account.Deposit(100m);
        account.Deposit(20.50m);
        account.Deposit(3m);
        account.Withdraw(40m);
        await Feeds.Start(database, number, "NZD");
        var variables = Variables.Of(database).WithFineract(standIn);
        variables["Channels__Intake__Interval"] = "00:00:01";
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        var feeds = await Feeds.Once(database, feeds => feeds[0].Limit == 4);

        Assert.That(feeds, Is.EqualTo(new[] { new FeedRow(number, 4, 4, 83.50m, Stopped: false) }), process.Output);
        Assert.That(standIn.Requests.Select(request => request.Method).Distinct(), Is.EqualTo(new[] { "GET" }));
        Assert.That(process.Output, Does.Not.Contain(Variables.FineractPassword));
    }
}
