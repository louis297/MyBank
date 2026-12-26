using System.Net;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>PE3 R27: bank-worker makes the runs of EOD, bank-api serves the read of one, and both hosts say whether one is under way.</summary>
public sealed class RunsOfEodTests
{
    private const string Current = "/operator/core/business-date";
    private const string Closed = "/operator/core/closed-business-dates";
    private const string Runs = "/operator/core/eod-runs";
    private const string ProofRuns = "/operator/core/proof-runs/0";
    private const string NotUnderWay = """{"name":"core:eod","status":"healthy","run":"notUnderWay"}""";

    /// <summary>Five dates are closed by one request, and none by the hosts that start again on the same database.</summary>
    [Test]
    public async Task One_request_closes_every_date_up_to_the_one_that_it_names_and_each_has_a_run_with_its_proof()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = Listener(operatorPort);
            await Ask(listener, "/operator/core/first-business-date", """{ "firstBusinessDate": "2027-03-01", "calendarMode": "fastForward" }""");
            Assert.That(await Ask(listener, "/operator/core/ledger-currencies", """{ "currency": "NZD" }"""), Is.EqualTo("""{"outcome":"kept"}"""));
            Assert.That(await Ask(listener, Closed, """{ "businessDate": "2027-03-05" }"""), Is.EqualTo("""{"outcome":"recorded"}"""));

            Assert.That(Text(await Once(listener, Current, body => Text(body, "businessDate") == "2027-03-06"), "businessDate"), Is.EqualTo("2027-03-06"), worker.Output);

            using var run = JsonDocument.Parse(await Read(listener, $"{Runs}/2027-03-03"));
            Assert.That(
                (Field(run.RootElement, "outcome"), Field(run.RootElement, "businessDate"), Field(run.RootElement, "run")), Is.EqualTo(("found", "2027-03-03", "ended")));
            Assert.That(
                run.RootElement.GetProperty("steps").EnumerateArray().Select(step => (Field(step, "step"), Field(step, "state"), step.GetProperty("counted").GetInt64())),
                Is.EqualTo(new[] { ("payInterest", "ended", 0L), ("accrueInterest", "ended", 0L), ("adjustInterest", "ended", 0L), ("makeDormant", "ended", 0L), ("proveBooks", "ended", 0L) }));

            using var proofs = JsonDocument.Parse(await Read(listener, ProofRuns));
            Assert.That(
                proofs.RootElement.GetProperty("proofRuns").EnumerateArray()
                    .Select(proof => (Field(proof, "requestId"), Field(proof, "runDate"), Field(proof, "books"), Field(proof, "runBy"))),
                Is.EqualTo(Enumerable.Range(1, 5).Select(day => ($"EOD-PROOF-2027-03-0{day}", $"2027-03-0{day}", "agree", "eod"))));

            foreach (var host in new[] { api, worker })
            {
                Assert.That(await Check(host, "core:eod", NotUnderWay), Is.EqualTo(NotUnderWay), host.Output);
                const string Agree = """{"name":"core:books","status":"healthy","books":"agree","proofRunId":"5","runDate":"2027-03-05","unbalancedCurrencies":"0","differingGlAccounts":"0","differingAccounts":"0"}""";
                Assert.That(await Check(host, "core:books", Agree), Is.EqualTo(Agree), host.Output);
                host.Terminate();
                Assert.That(await host.WaitForExit(), Is.Zero, host.Output);
            }
        }

        operatorPort = HostProcess.FreeLoopbackPort();
        await using var apiAgain = StartApi(database, operatorPort);
        await using var workerAgain = StartWorker(database);
        Assert.That(await Task.WhenAll(apiAgain.WaitUntilAlive(), workerAgain.WaitUntilAlive()), Has.All.True, apiAgain.Output + workerAgain.Output);
        await Task.Delay(TimeSpan.FromSeconds(3));
        using var again = Listener(operatorPort);
        Assert.That(Text(await Read(again, Current), "businessDate"), Is.EqualTo("2027-03-06"));
        Assert.That(await Read(again, $"{Runs}/2027-03-06"), Is.EqualTo("""{"outcome":"found","businessDate":"2027-03-06","run":"notBegun","steps":[]}"""));
        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    [Test]
    public async Task Bank_api_alone_runs_no_step()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = Listener(operatorPort);
        await Ask(listener, "/operator/core/first-business-date", """{ "firstBusinessDate": "2027-03-01", "calendarMode": "fastForward" }""");
        await Ask(listener, Closed, """{ "businessDate": "2027-03-01" }""");
        await Task.Delay(TimeSpan.FromSeconds(3));

        using var date = JsonDocument.Parse(await Read(listener, $"{Closed}/2027-03-01"));
        Assert.That((Field(date.RootElement, "state"), Field(date.RootElement.GetProperty("closeRequest"), "state")), Is.EqualTo(("open", "requested")));
        Assert.That(await Check(api, "core:eod", NotUnderWay), Is.EqualTo(NotUnderWay), api.Output);
        Assert.That(await Read(listener, $"{Runs}/2027-03-01"), Is.EqualTo("""{"outcome":"found","businessDate":"2027-03-01","run":"notBegun","steps":[]}"""));
    }

    /// <summary>A check of a host, once it is as expected, or as it is after 20 seconds.</summary>
    private static async Task<string?> Check(HostProcess host, string name, string expected)
    {
        var (status, body) = await host.HealthOnce(health => Named(health, name) == expected, TimeSpan.FromSeconds(20));
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        using var document = JsonDocument.Parse(body);
        return Named(document.RootElement, name);
    }

    private static string? Named(JsonElement health, string name) => health.GetProperty("checks").EnumerateArray()
        .Where(check => Field(check, "name") == name)
        .Select(check => check.GetRawText())
        .SingleOrDefault();

    private static string? Field(JsonElement element, string name) => element.GetProperty(name).GetString();
}
