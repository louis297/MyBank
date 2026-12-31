using System.Net;
using System.Text.Json;
using MyBank.Core.Ledger.Domain;
using MyBank.Hosts.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>MG3 R30 and R32: both hosts run over a core that a bank was taken on into, and bank-api says of its customers and accounts what they brought.</summary>
public sealed class LoadedBankTests
{
    [Test]
    public async Task Both_hosts_start_on_a_bank_that_was_taken_on_and_close_its_first_date()
    {
        await using var database = await TestRun.FreshDatabase(
            first: new FirstBusinessDate(BusinessDate.Of(2026, 12, 6), CalendarMode.FastForward, TimeProvider.System), currencies: [.. SmallBank.Currencies]);
        var bank = await SmallBank.Prepare(database);
        await bank.TakeOn(database);
        var brought = bank.Accounts[0].Account;
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);

        Assert.That(await Read(listener, $"{Customers}/{brought.Customer}"), Does.Contain("\"takenOnBatchNumber\":1"));
        Assert.That(
            await Read(listener, $"{Accounts}/{brought.Number}"),
            Does.Contain(
                $$$""""takenOn":{"batchNumber":1,"asAtDate":"2026-12-05","firstOpenedDate":"{{{brought.FirstOpenedOn}}}","unusedSinceDate":"{{{brought.UnusedSince}}}"}""""));
        Assert.That(
            await Read(listener, $"{Accounts}/{brought.Number}/interest"),
            Does.EndWith(""","accruedThroughDate":"2026-12-05","openingAccruedInterest":{"amount":"13.16000000","currency":"NZD"},"openingAsAtDate":"2026-12-05"}"""));

        Assert.That(Text(await Ask(listener, "/operator/core/proof-runs", """{ "requestId": "proof-1" }"""), "books"), Is.EqualTo("agree"));
        await BothSay(api, worker, "2026-12-06");

        await Ask(listener, "/operator/core/closed-business-dates", """{ "businessDate": "2026-12-06" }""");
        var stands = await Once(listener, "/operator/core/business-date", body => Text(body, "businessDate") == "2026-12-07");
        Assert.That(Text(stands, "businessDate"), Is.EqualTo("2026-12-07"), worker.Output);
        Assert.That(Text(await Read(listener, $"{Accounts}/{brought.Number}/interest"), "accruedThroughDate"), Is.EqualTo("2026-12-06"));
        await BothSay(api, worker, "2026-12-06");
        Assert.That(api.Output + worker.Output, Does.Not.Contain("of the small bank"), "no log holds a name or a stated reason");
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
    }

    /// <summary>Waits until core:books of both hosts is healthy, by a proof run of this date.</summary>
    private static async Task BothSay(HostProcess api, HostProcess worker, string runDate)
    {
        foreach (var host in new[] { api, worker })
        {
            var (status, body) = await host.HealthOnce(health => Books(health) == ("healthy", "agree", runDate), TimeSpan.FromSeconds(20));
            using var health = JsonDocument.Parse(body);
            Assert.That((status, Books(health.RootElement)), Is.EqualTo((HttpStatusCode.OK, ("healthy", "agree", runDate))), host.Output);
        }
    }

    private static (string?, string?, string?) Books(JsonElement health)
    {
        var check = health.GetProperty("checks").EnumerateArray().Single(its => its.GetProperty("name").GetString() == "core:books");
        string? Text(string field) => check.TryGetProperty(field, out var value) ? value.GetString() : null;
        return (Text("status"), Text("books"), Text("runDate"));
    }
}
