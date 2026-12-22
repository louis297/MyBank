using System.Net;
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
    public async Task A_host_whose_Fineract_is_not_there_starts_and_answers_200()
    {
        await using var database = await TestRun.FreshDatabase();
        var nowhere = $"http://127.0.0.1:{HostProcess.FreeLoopbackPort()}/fineract-provider/api/v1";
        await using var process = HostProcess.Start(host, HostProcess.FreeLoopbackPort(), Variables.Of(database).WithFineract(nowhere));

        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        using var health = await process.HealthOnceItAnswers(HttpStatusCode.OK);

        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK), process.Output);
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
