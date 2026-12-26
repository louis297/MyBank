using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>PE5 R18: bank-worker makes an account dormant that no customer has used, when it closes its dormancy date, and bank-api serves what became of it.</summary>
public sealed class DormantAccountTests
{
    private const string Quiet = "99-0001-0500007-000";
    private const string Used = "99-0001-0500015-000";

    [Test]
    public async Task An_account_that_nobody_uses_is_made_dormant_by_bank_worker_and_open_again_by_an_operator()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        await OpenTwoAccounts(listener);
        await IsPosted(listener, "credits", "OP-credit-1", Quiet, "100.00");
        await IsPosted(listener, "credits", "OP-credit-2", Used, "100.00");
        await CloseTo("2026-11-02", "2026-11-03");
        await IsPosted(listener, "debits", "OP-debit-1", Used, "10.00");

        await CloseTo("2026-11-04", "2026-11-05");

        Assert.That(await Stands(listener, Quiet), Is.EqualTo(("dormant", "2026-11-01", (string?)null)), "only an open account has a dormancy date");
        Assert.That(await Stands(listener, Used), Is.EqualTo(("open", "2026-11-03", "2026-11-06")));
        using var changes = JsonDocument.Parse(await Read(listener, $"{Accounts}/{Quiet}/state-changes/0"));
        var change = changes.RootElement.GetProperty("stateChanges").EnumerateArray().Single();
        Assert.That(
            (Field(change, "fromAccountState"), Field(change, "accountState"), Field(change, "changedDate"), Field(change, "changedBy"), Field(change, "reason")),
            Is.EqualTo(("open", "dormant", "2026-11-04", "eod", "Unused since 2026-11-01, for 3 business dates.")));
        using var run = JsonDocument.Parse(await Read(listener, "/operator/core/eod-runs/2026-11-04"));
        Assert.That(
            run.RootElement.GetProperty("steps").EnumerateArray().Select(step => (Field(step, "step"), Field(step, "state"), step.GetProperty("counted").GetInt64())),
            Is.EqualTo(new[]
            {
                ("payInterest", "ended", 0L), ("accrueInterest", "ended", 0L), ("adjustInterest", "ended", 0L), ("makeDormant", "ended", 1L), ("proveBooks", "ended", 0L),
            }));

        Assert.That(
            await Post(listener, "debits", "OP-debit-2", Quiet, "10.00"),
            Is.EqualTo($$"""{"outcome":"refused","reasonKind":"business","reason":"accountDormant","accountNumber":"{{Quiet}}"}"""));
        Assert.That(
            await Ask(
                listener,
                "/operator/core/account-state-changes",
                $$"""{ "requestId": "state-1", "accountNumber": "{{Quiet}}", "accountState": "open", "reason": "The customer came in" }"""),
            Is.EqualTo("""{"outcome":"changed","fromAccountState":"dormant","accountState":"open"}"""));
        Assert.That(await Stands(listener, Quiet), Is.EqualTo(("open", "2026-11-05", "2026-11-08")));
        await IsPosted(listener, "debits", "OP-debit-2", Quiet, "10.00");

        using var proofs = JsonDocument.Parse(await Read(listener, "/operator/core/proof-runs/0"));
        Assert.That(
            proofs.RootElement.GetProperty("proofRuns").EnumerateArray().Select(proof => (Field(proof, "runDate"), Field(proof, "books"))),
            Is.EqualTo(Enumerable.Range(1, 4).Select(day => ($"2026-11-0{day}", "agree"))));
        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);

        async Task CloseTo(string last, string next)
        {
            await Ask(listener, "/operator/core/closed-business-dates", $$"""{ "businessDate": "{{last}}" }""");
            var stands = await Once(listener, "/operator/core/business-date", body => Text(body, "businessDate") == next, seconds: 60);
            Assert.That(Text(stands, "businessDate"), Is.EqualTo(next), worker.Output);
        }
    }

    /// <summary>Starts the new core on 2026-11-01, with a product that sets a dormancy period of 3, and opens a customer with two accounts under it.</summary>
    private static async Task OpenTwoAccounts(HttpClient listener)
    {
        await StartTheCore(listener, "2026-11-01");
        foreach (var (path, body, answer) in new[]
        {
            (
                "/operator/core/gl-accounts",
                """{ "glAccountNumber": "1010-NZD", "name": "Settlement (NZD)", "glAccountType": "asset", "currency": "NZD", "hasSubledger": false }""",
                """{"outcome":"opened"}"""),
            (
                Products,
                """{ "productCode": "QNZD", "name": "Quiet account (NZD)", "currency": "NZD", "glAccountNumber": "2010-NZD", "paysInterest": false, "dormancyPeriodDays": 3 }""",
                """{"outcome":"opened"}"""),
            (Customers, """{ "requestId": "customer-1", "customerKind": "person", "name": "Aroha Ngata" }""", """{"outcome":"opened","customerNumber":"C100001"}"""),
            (Accounts, Account("account-1", "C100001", "QNZD"), Opened(Quiet)),
            (Accounts, Account("account-2", "C100001", "QNZD"), Opened(Used)),
        })
        {
            Assert.That(await Ask(listener, path, body), Is.EqualTo(answer), body);
        }
    }

    /// <summary>The state of an account, the date since which it is unused, and its dormancy date.</summary>
    private static async Task<(string? State, string? UnusedSince, string? DormancyDate)> Stands(HttpClient listener, string account)
    {
        var read = await Read(listener, $"{Accounts}/{account}");
        return (Text(read, "accountState"), Text(read, "unusedSinceDate"), Text(read, "dormancyDate"));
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

    private static string? Field(JsonElement element, string name) => element.GetProperty(name).GetString();
}
