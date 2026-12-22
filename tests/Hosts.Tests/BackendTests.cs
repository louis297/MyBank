using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH9 R4: a host with Fineract as its backend. The Fineract is a stand-in.</summary>
[TestFixture("bank-api")]
[TestFixture("bank-worker")]
public sealed class BackendTests(string host)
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
        var (status, body) = await process.HealthOnce(IsBackend("degraded", null));

        Assert.That((status, Backend(body)), Is.EqualTo((HttpStatusCode.OK, "{\"name\":\"channels:backend\",\"status\":\"degraded\"}")), process.Output);
    }

    [Test]
    public async Task The_fifth_check_has_Fineracts_business_date_and_follows_it_while_the_host_runs()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), Watching(database).WithFineract(standIn));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        var (status, body) = await process.HealthOnce(IsBackend("healthy", "2026-12-06"));
        Assert.That((status, Backend(body)), Is.EqualTo((HttpStatusCode.OK, "{\"name\":\"channels:backend\",\"status\":\"healthy\",\"businessDate\":\"2026-12-06\"}")), process.Output);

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
        Assert.That(Backend(away), Is.EqualTo("{\"name\":\"channels:backend\",\"status\":\"degraded\",\"businessDate\":\"2026-12-06\"}"));

        standIn.ComeBack();
        var (_, back) = await process.HealthOnce(IsBackend("healthy", "2026-12-06"));
        Assert.That(Backend(back), Does.Contain("\"healthy\""), process.Output);
    }

    private static Dictionary<string, string> Watching(TestDatabase database)
    {
        var variables = Variables.Of(database);
        variables["Channels__BackendWatch__Interval"] = "00:00:01";
        return variables;
    }

    /// <summary>The fifth check is the backend's, with this status and this date, or with no date.</summary>
    private static Func<JsonElement, bool> IsBackend(string status, string? date) => health =>
        health.GetProperty("checks") is var checks
        && checks.GetArrayLength() == 5
        && checks[4].GetProperty("status").GetString() == status
        && (checks[4].TryGetProperty("businessDate", out var given) ? given.GetString() : null) == date;

    private static string Backend(string health)
    {
        using var body = JsonDocument.Parse(health);
        var checks = body.RootElement.GetProperty("checks");
        return checks.GetArrayLength() == 5 ? checks[4].GetRawText() : $"{checks.GetArrayLength()} checks";
    }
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
        await StartFeed(database, number);
        var variables = Variables.Of(database).WithFineract(standIn);
        variables["Channels__Intake__Interval"] = "00:00:01";
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        var feed = await FeedOnceItServes(database, 4);

        Assert.That(feed, Is.EqualTo((4L, 4L, 83.50m, false)), process.Output);
        Assert.That(standIn.Requests.Select(request => request.Method).Distinct(), Is.EqualTo(new[] { "GET" }));
        Assert.That(process.Output, Does.Not.Contain(Variables.FineractPassword));
    }

    private static async Task StartFeed(TestDatabase database, string number)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "INSERT INTO channels.Feed (AccountNumber, Currency, StartedAt, StartedBy, LastSequenceNumber, LastStatementBalance, ServingLimit) " +
            "VALUES (@number, 'NZD', '2026-12-22T00:00:00+00:00', N'test', 0, 0, 0)",
            connection);
        command.Parameters.AddWithValue("@number", number);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>The one feed of the store, once its serving limit is so many, or after 60 seconds.</summary>
    private static async Task<(long Limit, long Last, decimal Balance, bool Stopped)> FeedOnceItServes(TestDatabase database, long limit)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        for (var n = 0; ; n++)
        {
            await using var command = new SqlCommand("SELECT ServingLimit, LastSequenceNumber, LastStatementBalance, StoppedSince FROM channels.Feed", connection);
            await using var reader = await command.ExecuteReaderAsync();
            await reader.ReadAsync();
            var feed = (reader.GetInt64(0), reader.GetInt64(1), reader.GetDecimal(2), !reader.IsDBNull(3));
            if (feed.Item1 == limit || n == 300)
            {
                return feed;
            }

            await Task.Delay(200);
        }
    }
}
