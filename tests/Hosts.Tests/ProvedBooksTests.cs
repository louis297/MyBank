using System.Net;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>
/// CL6 R17: bank-api proves the books of the new core and gives its trial balances, and both hosts say what the last proof run found. PE3 R19:
/// bank-worker proves them at the end of each close.
/// </summary>
public sealed class ProvedBooksTests
{
    private const string First = "99-0001-0500007-000";
    private const string BusinessDate = "/operator/core/business-date";
    private const string TrialBalance = "/operator/core/trial-balance";
    private const string OfTheFirstDate = $"{TrialBalance}/closed-business-dates/2027-03-01";
    private const string Comparison = "/operator/core/subledger-comparison";
    private const string ProofRuns = "/operator/core/proof-runs";
    private const string NotProved = """{"name":"core:books","status":"healthy","books":"notProved"}""";

    /// <summary>The books are proved after a close and a back-dated credit, and both hosts stop and start.</summary>
    [Test]
    public async Task The_books_are_proved_and_both_hosts_say_so_also_when_they_start_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        const string AtTheClose = """{"name":"core:books","status":"healthy","books":"agree","proofRunId":"1","runDate":"2027-03-01","unbalancedCurrencies":"0","differingGlAccounts":"0","differingAccounts":"0"}""";
        const string Agree = """{"name":"core:books","status":"healthy","books":"agree","proofRunId":"2","runDate":"2027-03-02","unbalancedCurrencies":"0","differingGlAccounts":"0","differingAccounts":"0"}""";
        string closed;
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = Listener(operatorPort);
            await PaidIn(listener, database);
            await BothSay(api, worker, NotProved);

            Assert.That(Totals(await Read(listener, TrialBalance)), Is.EqualTo(("found", true, "1500.00", "1500.00")));
            Assert.That(await Read(listener, Comparison), Does.StartWith("""{"outcome":"found","agrees":true,"glAccounts":[{"glAccountNumber":"2010-NZD","currency":"NZD","accounts":2,"keptBalances":{"amount":"500.00","currency":"NZD"},"glBalance":{"amount":"500.00","currency":"NZD"}"""));

            await Close(listener, worker, "2027-03-01", "2027-03-02");
            await BothSay(api, worker, AtTheClose);
            Assert.That(Text(await Credit(listener, "OP-credit-2", "50.00", """, "valueDate": "2027-03-01" """), "outcome"), Is.EqualTo("posted"));
            closed = await Read(listener, OfTheFirstDate);
            Assert.That(Totals(closed), Is.EqualTo(("found", true, "1500.00", "1500.00")));
            Assert.That(Totals(await Read(listener, TrialBalance)), Is.EqualTo(("found", true, "1550.00", "1550.00")));

            Assert.That(
                await Ask(listener, ProofRuns, """{ "requestId": "proof-1" }"""),
                Does.StartWith("""{"outcome":"recorded","proofRunId":"2","books":"agree","runDate":"2027-03-02","runBy":"ana",""").And.EndsWith(""","unbalancedCurrencies":0,"differingGlAccounts":0,"differingAccounts":0}"""));
            await BothSay(api, worker, Agree);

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
        await BothSay(apiAgain, workerAgain, Agree);
        Assert.That(await Read(again, OfTheFirstDate), Is.EqualTo(closed));
        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>A kept balance that is 0.01 too high makes both hosts degraded, and stops nothing. Once it is put right a proof run says so.</summary>
    [Test]
    public async Task Books_that_differ_make_both_hosts_degraded_and_stop_nothing()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        await PaidIn(listener, database);
        await Books.WriteKeptBalance(database, First, "500.01");

        Assert.That(
            await Ask(listener, ProofRuns, """{ "requestId": "proof-1" }"""),
            Does.StartWith("""{"outcome":"recorded","proofRunId":"1","books":"differ",""").And.EndsWith(""","unbalancedCurrencies":0,"differingGlAccounts":1,"differingAccounts":1}"""));
        foreach (var body in await BothSay(
            api, worker, """{"name":"core:books","status":"degraded","books":"differ","proofRunId":"1","runDate":"2027-03-01","unbalancedCurrencies":"0","differingGlAccounts":"1","differingAccounts":"1"}"""))
        {
            Assert.That(Text(body, "status"), Is.EqualTo("degraded"));
        }

        Assert.That(Text(await Credit(listener, "OP-credit-2", "50.00"), "outcome"), Is.EqualTo("posted"));
        await Close(listener, worker, "2027-03-01", "2027-03-02");
        await BothSay(
            api, worker, """{"name":"core:books","status":"degraded","books":"differ","proofRunId":"2","runDate":"2027-03-01","unbalancedCurrencies":"0","differingGlAccounts":"1","differingAccounts":"1"}""");

        await Books.WriteKeptBalance(database, First, "550.00");
        Assert.That(Text(await Ask(listener, ProofRuns, """{ "requestId": "proof-2" }"""), "books"), Is.EqualTo("agree"));
        await BothSay(
            api, worker, """{"name":"core:books","status":"healthy","books":"agree","proofRunId":"3","runDate":"2027-03-02","unbalancedCurrencies":"0","differingGlAccounts":"0","differingAccounts":"0"}""");
        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>Starts the new core with a settlement account and capital, pays 1,000.00 in, and credits the first account with 500.00.</summary>
    private static async Task PaidIn(HttpClient listener, TestDatabase database)
    {
        await OpenTheFirst(listener);
        foreach (var (number, name, type) in new[] { ("1010-NZD", "Settlement (NZD)", "asset"), ("3010-NZD", "Capital (NZD)", "equity") })
        {
            var opened = await Ask(
                listener,
                "/operator/core/gl-accounts",
                $$"""{ "glAccountNumber": "{{number}}", "name": "{{name}}", "glAccountType": "{{type}}", "currency": "NZD", "hasSubledger": false }""");
            Assert.That(opened, Is.EqualTo("""{"outcome":"opened"}"""), number);
        }

        var paidIn = await Ask(listener, "/operator/core/postings", """
            { "postingReference": "OP-capital-1", "lines": [
              { "glAccountNumber": "1010-NZD", "side": "debit", "amount": { "amount": "1000.00", "currency": "NZD" } },
              { "glAccountNumber": "3010-NZD", "side": "credit", "amount": { "amount": "1000.00", "currency": "NZD" } }] }
            """);
        Assert.That(Text(paidIn, "outcome"), Is.EqualTo("posted"), paidIn);
        Assert.That(Text(await Credit(listener, "OP-credit-1", "500.00"), "outcome"), Is.EqualTo("posted"));
    }

    private static Task<string> Credit(HttpClient listener, string reference, string amount, string more = "") => Ask(
        listener,
        "/operator/core/credits",
        $$$"""{ "postingReference": "{{{reference}}}", "accountNumber": "{{{First}}}", "amount": { "amount": "{{{amount}}}", "currency": "NZD" }, "glAccountNumber": "1010-NZD"{{{more}}} }""");

    /// <summary>Asks for the close of the business date, and waits until bank-worker has opened the next.</summary>
    private static async Task Close(HttpClient listener, HostProcess worker, string date, string next)
    {
        await Ask(listener, "/operator/core/closed-business-dates", $$"""{ "businessDate": "{{date}}" }""");
        var opened = await Once(listener, BusinessDate, body => Text(body, "businessDate") == next);
        Assert.That(Text(opened, "businessDate"), Is.EqualTo(next), worker.Output);
    }

    /// <summary>Waits until core:books of both hosts is as expected, straight after core:business-date, and gives what each answered.</summary>
    private static async Task<List<string>> BothSay(HostProcess api, HostProcess worker, string books)
    {
        List<string> bodies = [];
        foreach (var host in new[] { api, worker })
        {
            var (status, body) = await host.HealthOnce(health => CheckAfterTheDate(health) == books, TimeSpan.FromSeconds(20));
            using var health = JsonDocument.Parse(body);
            Assert.That((status, CheckAfterTheDate(health.RootElement)), Is.EqualTo((HttpStatusCode.OK, books)), host.Output);
            bodies.Add(body);
        }

        return bodies;
    }

    private static string? CheckAfterTheDate(JsonElement health) => health.GetProperty("checks").EnumerateArray()
        .SkipWhile(check => check.GetProperty("name").GetString() != "core:business-date")
        .Skip(1)
        .Select(check => check.GetRawText())
        .FirstOrDefault();

    /// <summary>The outcome of a trial balance, whether it is balanced, and the two totals of NZD.</summary>
    private static (string?, bool, string?, string?) Totals(string body)
    {
        using var document = JsonDocument.Parse(body);
        var nzd = document.RootElement.GetProperty("currencies").EnumerateArray().Single(its => its.GetProperty("currency").GetString() == "NZD");
        return (
            document.RootElement.GetProperty("outcome").GetString(),
            document.RootElement.GetProperty("balanced").GetBoolean(),
            nzd.GetProperty("debits").GetProperty("amount").GetString(),
            nzd.GetProperty("credits").GetProperty("amount").GetString());
    }
}
