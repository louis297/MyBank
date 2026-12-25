using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>CL5 R23: bank-api restrains the accounts of the new core by holds, account freezes and states, and both hosts keep it.</summary>
public sealed class RestrainedAccountTests
{
    private const string First = "99-0001-0500007-000";
    private const string Second = "99-0001-0500023-000";
    private const string BusinessDate = "/operator/core/business-date";

    /// <summary>One account is held, frozen, emptied and closed, another is dormant for a while, and then both hosts stop and start.</summary>
    [Test]
    public async Task An_account_is_held_frozen_dormant_and_closed_and_is_so_when_the_hosts_start_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        List<string> before;
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = Listener(operatorPort);
            await OpenTheFirst(listener);
            await Ask(
                listener,
                "/operator/core/gl-accounts",
                """{ "glAccountNumber": "1010-NZD", "name": "Settlement (NZD)", "glAccountType": "asset", "currency": "NZD", "hasSubledger": false }""");
            var credit = await Post(listener, "credits", "OP-credit-1", First, "500.00");
            Assert.That(Text(credit, "outcome"), Is.EqualTo("posted"), credit + api.Output);

            await AHoldSetsMoneyAside(listener, api);
            await AFreezeStopsDebits(listener);
            await ADormantAccountTakesCreditsAlone(listener);
            await AnEmptyAccountIsClosedForGood(listener, Text(credit, "postingId")!);

            await Ask(listener, "/operator/core/closed-business-dates", """{ "businessDate": "2027-03-01" }""");
            var opened = await Once(listener, BusinessDate, body => Text(body, "businessDate") == "2027-03-02");
            Assert.That(Text(opened, "businessDate"), Is.EqualTo("2027-03-02"), worker.Output);
            Assert.That(await Hold(listener, "hold-3", Second, "5.00"), Is.EqualTo("""{"outcome":"placed","holdId":"2"}"""));
            Assert.That(await Read(listener, $"{Accounts}/{Second}/holds"), Does.Contain("\"placedDate\":\"2027-03-02\""));

            before = await AsItStands(listener);
            foreach (var host in new[] { api, worker })
            {
                host.Terminate();
                Assert.That(await host.WaitForExit(), Is.Zero, host.Output);
            }
        }

        operatorPort = HostProcess.FreeLoopbackPort();
        await using var apiAgain = StartApi(database, operatorPort);
        await using var workerAgain = StartWorker(database);
        Assert.That(await Task.WhenAll(apiAgain.WaitUntilAlive(), workerAgain.WaitUntilAlive()), Has.All.True, apiAgain.Output + workerAgain.Output);
        using var again = Listener(operatorPort);
        Assert.That(await AsItStands(again), Is.EqualTo(before));
        Assert.That(await Stands(again, First), Is.EqualTo(("closed", "0.00", "0.00", "0.00")));
        Assert.That(await Stands(again, Second), Is.EqualTo(("open", "20.00", "5.00", "15.00")));
        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    private static async Task AHoldSetsMoneyAside(HttpClient listener, HostProcess api)
    {
        Assert.That(await Hold(listener, "hold-1", First, "120.00"), Is.EqualTo("""{"outcome":"placed","holdId":"1"}"""), api.Output);
        Assert.That(await Stands(listener, First), Is.EqualTo(("open", "500.00", "120.00", "380.00")));
        Assert.That(await Lines(listener), Is.EqualTo(new[] { ("credit", "500.00") }), "a hold posts nothing");
        Assert.That(Amount(await Read(listener, "/operator/core/gl-accounts/2010-NZD"), "balance"), Is.EqualTo("500.00"));

        Assert.That(
            await Post(listener, "debits", "OP-debit-1", First, "400.00"),
            Is.EqualTo("""{"outcome":"refused","reasonKind":"business","reason":"insufficientFunds","availableBalance":{"amount":"380.00","currency":"NZD"}}"""));
        Assert.That(
            await Ask(listener, "/operator/core/released-holds", """{ "holdId": "1", "reason": "Inquiry closed" }"""), Is.EqualTo("""{"outcome":"released","holdId":"1"}"""));
        await IsPosted(listener, "debits", "OP-debit-1", First, "400.00");
    }

    private static async Task AFreezeStopsDebits(HttpClient listener)
    {
        Assert.That(
            await Ask(
                listener,
                "/operator/core/account-freezes",
                $$"""{ "requestId": "freeze-1", "accountNumber": "{{First}}", "blocks": "debits", "reason": "Order of the District Court" }"""),
            Is.EqualTo("""{"outcome":"placed","accountFreezeId":"1"}"""));
        Assert.That(
            await Post(listener, "debits", "OP-debit-2", First, "10.00"),
            Is.EqualTo($$"""{"outcome":"refused","reasonKind":"business","reason":"accountFrozen","accountNumber":"{{First}}","accountFreezeId":"1","blocks":"debits"}"""));
        await IsPosted(listener, "credits", "OP-credit-2", First, "50.00");
        Assert.That(
            await Ask(listener, "/operator/core/lifted-account-freezes", """{ "accountFreezeId": "1", "reason": "Order discharged" }"""),
            Is.EqualTo("""{"outcome":"lifted","accountFreezeId":"1"}"""));
        await IsPosted(listener, "debits", "OP-debit-2", First, "10.00");
    }

    private static async Task ADormantAccountTakesCreditsAlone(HttpClient listener)
    {
        Assert.That(await Change(listener, "state-1", Second, "dormant"), Is.EqualTo("""{"outcome":"changed","fromAccountState":"open","accountState":"dormant"}"""));
        await IsPosted(listener, "credits", "OP-credit-3", Second, "20.00");
        Assert.That(
            await Post(listener, "debits", "OP-debit-3", Second, "5.00"),
            Is.EqualTo($$"""{"outcome":"refused","reasonKind":"business","reason":"accountDormant","accountNumber":"{{Second}}"}"""));
        Assert.That(await Change(listener, "state-2", Second, "open"), Is.EqualTo("""{"outcome":"changed","fromAccountState":"dormant","accountState":"open"}"""));
    }

    private static async Task AnEmptyAccountIsClosedForGood(HttpClient listener, string firstCredit)
    {
        Assert.That(
            await Change(listener, "state-3", First, "closed"),
            Is.EqualTo("""{"outcome":"refused","reason":"balanceNotZero","balance":{"amount":"140.00","currency":"NZD"}}"""));
        await IsPosted(listener, "debits", "OP-debit-4", First, "140.00");
        Assert.That(await Change(listener, "state-3", First, "closed"), Is.EqualTo("""{"outcome":"changed","fromAccountState":"open","accountState":"closed"}"""));

        var closed = $"\"reason\":\"accountClosed\",\"accountNumber\":\"{First}\"";
        Assert.That(await Post(listener, "credits", "OP-credit-4", First, "1.00"), Is.EqualTo($$"""{"outcome":"refused","reasonKind":"business",{{closed}}}"""));
        Assert.That(
            await Ask(listener, "/operator/core/reversals", $$"""{ "postingReference": "OP-undo-1", "reversesPostingId": "{{firstCredit}}" }"""),
            Is.EqualTo($$"""{"outcome":"refused","reasonKind":"business",{{closed}}}"""));
        Assert.That(await Hold(listener, "hold-2", First, "1.00"), Is.EqualTo($$"""{"outcome":"refused",{{closed}}}"""));
        Assert.That(
            await Lines(listener),
            Is.EqualTo(new[] { ("credit", "500.00"), ("debit", "400.00"), ("credit", "50.00"), ("debit", "10.00"), ("debit", "140.00") }));
    }

    /// <summary>What both accounts are, their holds, and the lines of the first, as the routes give them.</summary>
    private static async Task<List<string>> AsItStands(HttpClient listener)
    {
        List<string> read = [];
        foreach (var path in new[] { First, Second, $"{First}/holds", $"{Second}/holds", $"{First}/lines/0" })
        {
            read.Add(await Read(listener, $"{Accounts}/{path}"));
        }

        return read;
    }

    private static async Task<(string? State, string? Balance, string? OnHold, string? Available)> Stands(HttpClient listener, string account)
    {
        var read = await Read(listener, $"{Accounts}/{account}");
        return (Text(read, "accountState"), Amount(read, "balance"), Amount(read, "amountOnHold"), Amount(read, "availableBalance"));
    }

    private static async Task<List<(string?, string?)>> Lines(HttpClient listener)
    {
        using var document = JsonDocument.Parse(await Read(listener, $"{Accounts}/{First}/lines/0"));
        return [.. document.RootElement.GetProperty("lines").EnumerateArray().Select(line => (line.GetProperty("side").GetString(), line.GetProperty("amount").GetProperty("amount").GetString()))];
    }

    private static async Task IsPosted(HttpClient listener, string route, string reference, string account, string amount)
    {
        var answer = await Post(listener, route, reference, account, amount);
        Assert.That(Text(answer, "outcome"), Is.EqualTo("posted"), $"{reference}: {answer}");
    }

    private static Task<string> Post(HttpClient listener, string route, string reference, string account, string amount) => Ask(
        listener,
        $"/operator/core/{route}",
        $$$"""{ "postingReference": "{{{reference}}}", "accountNumber": "{{{account}}}", "amount": { "amount": "{{{amount}}}", "currency": "NZD" }, "glAccountNumber": "1010-NZD" }""");

    private static Task<string> Hold(HttpClient listener, string requestId, string account, string amount) => Ask(
        listener,
        "/operator/core/holds",
        $$$"""{ "requestId": "{{{requestId}}}", "accountNumber": "{{{account}}}", "amount": { "amount": "{{{amount}}}", "currency": "NZD" }, "reason": "Cheque 000117 under inquiry" }""");

    private static Task<string> Change(HttpClient listener, string requestId, string account, string state) => Ask(
        listener,
        "/operator/core/account-state-changes",
        $$"""{ "requestId": "{{requestId}}", "accountNumber": "{{account}}", "accountState": "{{state}}", "reason": "At the request of the customer" }""");

    private static string? Amount(string body, string field)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty(field).GetProperty("amount").GetString();
    }
}
