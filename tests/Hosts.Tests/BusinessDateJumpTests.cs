using System.Net;
using System.Text;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH10 R32 to R34 and R44: a business date of Fineract that jumps, end to end, with both hosts and a stand-in.</summary>
public sealed class BusinessDateJumpTests
{
    private const string Number = "99-0001-0000002-000";
    private const string OperatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";

    [Test]
    public async Task While_the_bank_is_held_no_statement_is_made_and_once_an_operator_confirms_the_date_they_are()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3)).Deposit(100m);
        await Feeds.Start(database, Number, "NZD");
        await Feeds.Give(database, Number, "harbour-traders");
        var operatorPort = HostProcess.FreeLoopbackPort();
        var ofApi = Variables.Of(database);
        ofApi["Operator__Url"] = $"http://127.0.0.1:{operatorPort}";
        ofApi["Operator__Credentials__ana"] = OperatorSecret;
        var ofWorker = Variables.Of(database).WithFineract(standIn);
        ofWorker["Channels__Intake__Interval"] = "00:00:01";
        await using var api = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), ofApi);
        await using var worker = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), ofWorker);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        await api.LetIn(listener, "harbour-traders");
        await Feeds.Once(database, feeds => feeds[0].Limit == 1);

        standIn.BusinessDate = new DateOnly(2027, 1, 5);

        foreach (var host in new[] { worker, api })
        {
            var (status, health) = await host.HealthOnce(body => FeedsCheck(body).Held is not null);
            using var body = JsonDocument.Parse(health);
            Assert.That((status, FeedsCheck(body.RootElement)), Is.EqualTo((HttpStatusCode.OK, ("degraded", "2027-01-05"))), worker.Output);
        }

        Assert.That(await Statement(api), Is.EqualTo("503 statementNotReady"));
        Assert.That(worker.Output.Split('\n').Count(line => line.Contains("fail:", StringComparison.Ordinal)), Is.EqualTo(1), worker.Output);

        using var content = new StringContent("""{"businessDate":"2027-01-05"}""", Encoding.UTF8, "application/json");
        using var confirmed = await listener.PostAsync("/operator/channels/confirmed-business-dates", content);
        Assert.That(await confirmed.Content.ReadAsStringAsync(), Is.EqualTo("""{"outcome":"confirmed"}"""));

        Assert.That(await StatementOnceMade(api), Is.EqualTo("200 application/xml"), worker.Output);
        foreach (var host in new[] { worker, api })
        {
            var (_, health) = await host.HealthOnce(body => FeedsCheck(body).Held is null);
            using var body = JsonDocument.Parse(health);
            Assert.That(FeedsCheck(body.RootElement), Is.EqualTo(("healthy", (string?)null)));
        }
    }

    /// <summary>The check channels:feeds: its status, and the business date that the bank is held at.</summary>
    private static (string? Status, string? Held) FeedsCheck(JsonElement health)
    {
        var check = health.GetProperty("checks").EnumerateArray().Single(check => check.GetProperty("name").GetString() == "channels:feeds");
        return (check.GetProperty("status").GetString(), check.TryGetProperty("heldBusinessDate", out var held) ? held.GetString() : null);
    }

    /// <summary>What the statement route answers for 2026-12-06, which was Fineract's date before the jump.</summary>
    private static async Task<string> Statement(HostProcess api)
    {
        using var response = await api.Client.GetAsync($"/v1/accounts/{Number}/statements/2026-12-06");
        if (response.StatusCode == HttpStatusCode.OK)
        {
            return $"200 {response.Content.Headers.ContentType?.MediaType}";
        }

        using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return $"{(int)response.StatusCode} {error.RootElement.GetProperty("kind").GetString()}";
    }

    /// <summary>The same, once there is a statement, or after 30 seconds.</summary>
    private static async Task<string> StatementOnceMade(HostProcess api)
    {
        for (var n = 0; ; n++)
        {
            var answer = await Statement(api);
            if (answer.StartsWith("200", StringComparison.Ordinal) || n == 150)
            {
                return answer;
            }

            await Task.Delay(200);
        }
    }
}
