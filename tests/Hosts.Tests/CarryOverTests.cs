using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CO2 R11, R13, R18 and R20: both hosts on the new core over a store whose feeds are in Fineract, and the carry-over that an operator asks bank-api for.</summary>
public sealed class CarryOverTests
{
    private const string Number = "99-0001-0000002-000";

    [Test]
    public async Task Bank_api_asks_the_new_core_what_stands_in_the_way()
    {
        await using var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, Number, "NZD");
        await Feeds.PutIn(database, "fineract");
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), OperatorListenerTests.Variables(database, operatorPort).WithTheNewCore(("NZD", "1010-NZD")));
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = NewCoreHosts.Listener(operatorPort);

        using var response = await listener.GetAsync("/operator/channels/carry-overs/fineract/newcore");
        var body = await response.Content.ReadAsStringAsync();

        // The core has no business date and no account yet, and the feed was never checked.
        Assert.That(body, Does.StartWith("""{"result":"notReady","from":"fineract","to":"newcore","arrivingSideChecked":true,"waitingWork":{"instructions":0,"recalls":0,"clearingBookings":0},"reasons":["backendUnreachable"],"""), api.Output);
        Assert.That(body, Does.Contain("""reasons":["notChecked","unknownAccount"]}"""));
    }

    /// <summary>A feed with no entry, which Fineract agreed with on the date of the change, goes on in an account of the new core that holds nothing yet.</summary>
    [Test]
    public async Task After_the_carry_over_both_hosts_are_healthy_and_the_feed_goes_on_in_the_new_core()
    {
        const string number = "99-0001-0500007-000";
        await using var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, number, "NZD");
        await Feeds.PutIn(database, "fineract");
        await Feeds.AgreedWithNothing(database, "2027-03-01");
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), OnTheNewCore(OperatorListenerTests.Variables(database, operatorPort)));
        await using var worker = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), OnTheNewCore(Variables.Of(database)));
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = NewCoreHosts.Listener(operatorPort);
        await NewCoreHosts.OpenTheFirst(listener);
        foreach (var host in new[] { api, worker })
        {
            var (_, before) = await host.HealthOnce(FeedsCheck("degraded", "1"), TimeSpan.FromSeconds(20));
            Assert.That(before, Does.Contain("\"inAnotherBackend\":\"1\""), host.Output);
        }

        var answer = await NewCoreHosts.Ask(listener, "/operator/channels/carry-overs", """{ "from": "fineract", "to": "newcore" }""");

        Assert.That(answer, Does.StartWith("""{"result":"carriedOver","from":"fineract","to":"newcore","arrivingSideChecked":true,"acceptedBusinessDate":"2027-03-01","backendBusinessDate":"2027-03-01","""), api.Output);
        foreach (var host in new[] { api, worker })
        {
            var (_, after) = await host.HealthOnce(FeedsCheck("healthy", "0"), TimeSpan.FromSeconds(20));
            Assert.That(after, Does.Contain("""{"name":"channels:feeds","status":"healthy",""").And.Contain("\"inAnotherBackend\":\"0\""), host.Output);
        }

        await NewCoreHosts.Ask(
            listener, "/operator/core/gl-accounts", """{ "glAccountNumber": "1010-NZD", "name": "Settlement (NZD)", "glAccountType": "asset", "currency": "NZD", "hasSubledger": false }""");
        Assert.That(
            await NewCoreHosts.Ask(
                listener,
                "/operator/core/credits",
                $$"""{ "postingReference": "OP-credit-1", "accountNumber": "{{number}}", "amount": { "amount": "250.00", "currency": "NZD" }, "glAccountNumber": "1010-NZD" }"""),
            Does.Contain("\"outcome\":\"posted\""), api.Output);
        Assert.That(await Feeds.Once(database, feeds => feeds[0].Limit == 1), Is.EqualTo(new[] { new FeedRow(number, 1, 1, 250m, Stopped: false) }), worker.Output);
    }

    private static Dictionary<string, string> OnTheNewCore(Dictionary<string, string> variables)
    {
        variables["Channels__Intake__Interval"] = "00:00:01";
        variables["Channels__BackendWatch__Interval"] = "00:00:01";
        return variables.WithTheNewCore(("NZD", "1010-NZD"));
    }

    private static Func<JsonElement, bool> FeedsCheck(string status, string inAnotherBackend) => health => health.GetProperty("checks").EnumerateArray().Any(
        check => check.GetProperty("name").GetString() == "channels:feeds"
            && check.GetProperty("status").GetString() == status
            && check.TryGetProperty("inAnotherBackend", out var number) && number.GetString() == inAnotherBackend);
}
