using System.Net;
using System.Text;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>
/// CL1 R27 to R29: both hosts compose the new core, bank-api asks for a close, and bank-worker carries it out. CL3 R26: bank-api serves
/// the chart, the postings and the balances.
/// </summary>
public sealed class LedgerTests
{
    private const string OperatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";
    private const string FirstBusinessDates = "/operator/core/first-business-date";
    private const string Current = "/operator/core/business-date";
    private const string Closed = "/operator/core/closed-business-dates";
    private const string LedgerCurrencies = "/operator/core/ledger-currencies";
    private const string GlAccounts = "/operator/core/gl-accounts";
    private const string Postings = "/operator/core/postings";
    private const string Reversals = "/operator/core/reversals";
    private const string FastForward = """{ "firstBusinessDate": "2027-03-01", "calendarMode": "fastForward" }""";

    [Test]
    public async Task With_a_core_that_was_never_started_both_hosts_start_and_bank_worker_says_so_once()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var api = StartApi(database, HostProcess.FreeLoopbackPort());
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);

        foreach (var host in new[] { api, worker })
        {
            Assert.That(await Core(host, "none"), Is.EqualTo("""{"name":"core:business-date","status":"healthy","state":"none"}"""), host.Output);
        }

        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.That(worker.Output.Split('\n'), Has.Exactly(1).Contains("The new core has no business date."), worker.Output);
        Assert.That(worker.Output, Does.Not.Contain("fail:"));
    }

    [Test]
    public async Task In_fast_forward_a_close_that_an_operator_asks_for_is_done_and_holds_when_the_hosts_start_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);

            Assert.That(await Ask(listener, FirstBusinessDates, FastForward), Is.EqualTo("""{"outcome":"set","firstBusinessDate":"2027-03-01","calendarMode":"fastForward"}"""));
            foreach (var host in new[] { api, worker })
            {
                Assert.That(await Core(host, "open"), Is.EqualTo(Open("2027-03-01")), host.Output);
            }

            Assert.That(await Ask(listener, Closed, """{ "businessDate": "2027-03-01" }"""), Is.EqualTo("""{"outcome":"recorded"}"""));

            Assert.That(Text(await Once(listener, Current, body => Text(body, "businessDate") == "2027-03-02"), "businessDate"), Is.EqualTo("2027-03-02"), worker.Output);
            using var first = JsonDocument.Parse(await Read(listener, $"{Closed}/2027-03-01"));
            Assert.That(
                (first.RootElement.GetProperty("state").GetString(), first.RootElement.GetProperty("closeRequest").GetProperty("state").GetString()),
                Is.EqualTo(("closed", "done")));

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
        await Task.Delay(TimeSpan.FromSeconds(3));

        foreach (var host in new[] { apiAgain, workerAgain })
        {
            Assert.That(await Core(host, "open"), Is.EqualTo(Open("2027-03-02")), host.Output);
        }
    }

    [Test]
    public async Task Bank_api_alone_closes_nothing_and_serves_the_routes_at_the_operator_listener_alone()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        await Ask(listener, FirstBusinessDates, FastForward);
        await Ask(listener, Closed, """{ "businessDate": "2027-03-01" }""");
        await Task.Delay(TimeSpan.FromSeconds(3));

        using var date = JsonDocument.Parse(await Read(listener, $"{Closed}/2027-03-01"));
        Assert.That(
            (date.RootElement.GetProperty("state").GetString(), date.RootElement.GetProperty("closeRequest").GetProperty("state").GetString()),
            Is.EqualTo(("open", "requested")));

        foreach (var (method, path) in new[] { ("POST", FirstBusinessDates), ("GET", Current), ("POST", Closed), ("GET", $"{Closed}/2027-03-01") })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            using var answer = await api.Client.SendAsync(request);
            Assert.That((answer.StatusCode, await answer.Content.ReadAsStringAsync()), Is.EqualTo((HttpStatusCode.NotFound, "")), path);
        }
    }

    [Test]
    public async Task The_books_are_kept_through_bank_api_and_are_as_they_were_when_the_hosts_start_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        string[] reads = [GlAccounts, $"{GlAccounts}/1010-NZD", $"{GlAccounts}/1010-NZD/balances/2027-03-01", $"{GlAccounts}/3010-NZD"];
        List<string> before = [];
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
            await Ask(listener, FirstBusinessDates, FastForward);

            Assert.That(await Ask(listener, LedgerCurrencies, """{ "currency": "NZD" }"""), Is.EqualTo("""{"outcome":"kept"}"""), api.Output);
            foreach (var (number, name, type, hasSubledger) in new[]
            {
                ("1010-NZD", "Settlement (NZD)", "asset", "false"), ("2010-NZD", "Customer deposits (NZD)", "liability", "true"), ("3010-NZD", "Capital (NZD)", "equity", "false"),
            })
            {
                var opened = await Ask(
                    listener, GlAccounts, $$"""{ "glAccountNumber": "{{number}}", "name": "{{name}}", "glAccountType": "{{type}}", "currency": "NZD", "hasSubledger": {{hasSubledger}} }""");
                Assert.That(opened, Is.EqualTo("""{"outcome":"opened"}"""), number);
            }

            var first = await Ask(listener, Postings, Posting("OP-1", "100.00"));
            Assert.That((Text(first, "outcome"), Text(first, "bookingDate")), Is.EqualTo(("posted", "2027-03-01")), first);
            Assert.That(Text(await Read(listener, $"{Postings}/{Text(first, "postingId")}"), "postingReference"), Is.EqualTo("OP-1"));
            Assert.That(await Balance(listener, $"{GlAccounts}/1010-NZD"), Is.EqualTo("100.00"));

            await Ask(listener, Closed, """{ "businessDate": "2027-03-01" }""");
            await Once(listener, Current, body => Text(body, "businessDate") == "2027-03-02");
            var second = await Ask(listener, Postings, Posting("OP-2", "40.00"));
            Assert.That((Text(second, "outcome"), Text(second, "bookingDate")), Is.EqualTo(("posted", "2027-03-02")), second);

            var reversal = await Ask(listener, Reversals, $$"""{ "postingReference": "OP-1-undo", "reversesPostingId": "{{Text(first, "postingId")}}" }""");
            Assert.That((Text(reversal, "outcome"), Text(reversal, "bookingDate"), Text(reversal, "valueDate")), Is.EqualTo(("posted", "2027-03-02", "2027-03-01")), reversal);
            Assert.That(await Balance(listener, $"{GlAccounts}/1010-NZD/balances/2027-03-01"), Is.EqualTo("100.00"));
            Assert.That(await Balance(listener, $"{GlAccounts}/1010-NZD"), Is.EqualTo("40.00"));

            reads = [.. reads, .. new[] { first, second, reversal }.Select(posting => $"{Postings}/{Text(posting, "postingId")}")];
            foreach (var path in reads)
            {
                before.Add(await Read(listener, path));
            }

            foreach (var host in new[] { api, worker })
            {
                Assert.That(await Core(host, "open"), Is.EqualTo(Open("2027-03-02")), host.Output);
                host.Terminate();
                Assert.That(await host.WaitForExit(), Is.Zero, host.Output);
            }
        }

        operatorPort = HostProcess.FreeLoopbackPort();
        await using var apiAgain = StartApi(database, operatorPort);
        await using var workerAgain = StartWorker(database);
        Assert.That(await Task.WhenAll(apiAgain.WaitUntilAlive(), workerAgain.WaitUntilAlive()), Has.All.True, apiAgain.Output + workerAgain.Output);
        using var again = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        List<string> after = [];
        foreach (var path in reads)
        {
            after.Add(await Read(again, path));
        }

        Assert.That(after, Is.EqualTo(before));
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
    }

    [Test]
    public async Task The_routes_of_the_books_are_served_at_the_operator_listener_alone()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        Assert.That(await Read(listener, GlAccounts), Is.EqualTo("""{"ledgerCurrencies":[],"glAccounts":[]}"""));

        foreach (var host in new[] { api, worker })
        {
            foreach (var (method, path) in new[]
            {
                ("POST", LedgerCurrencies), ("POST", GlAccounts), ("GET", GlAccounts), ("GET", $"{GlAccounts}/1010-NZD"), ("GET", $"{GlAccounts}/1010-NZD/balances/2027-03-01"),
                ("POST", Postings), ("POST", Reversals), ("GET", $"{Postings}/17"),
            })
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                using var answer = await host.Client.SendAsync(request);
                Assert.That((answer.StatusCode, await answer.Content.ReadAsStringAsync()), Is.EqualTo((HttpStatusCode.NotFound, "")), $"{method} {path}");
            }
        }
    }

    /// <summary>A GL posting that debits the settlement account and credits capital.</summary>
    private static string Posting(string reference, string amount) => $$$"""
        { "postingReference": "{{{reference}}}", "lines": [
          { "glAccountNumber": "1010-NZD", "side": "debit", "amount": { "amount": "{{{amount}}}", "currency": "NZD" } },
          { "glAccountNumber": "3010-NZD", "side": "credit", "amount": { "amount": "{{{amount}}}", "currency": "NZD" } }] }
        """;

    private static async Task<string?> Balance(HttpClient listener, string path)
    {
        using var document = JsonDocument.Parse(await Read(listener, path));
        return document.RootElement.GetProperty("balance").GetProperty("amount").GetString();
    }

    private static HostProcess StartApi(TestDatabase database, int operatorPort)
    {
        var variables = OperatorListenerTests.Variables(database, operatorPort);
        return HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
    }

    private static HostProcess StartWorker(TestDatabase database)
    {
        var variables = Variables.Of(database);
        variables["Core__Eod__Interval"] = "00:00:01";
        return HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
    }

    private static string Open(string date) =>
        $$"""{"name":"core:business-date","status":"healthy","state":"open","businessDate":"{{date}}","calendarMode":"fastForward"}""";

    /// <summary>The check core:business-date of a host, once it has the state, or none when the host has no such check.</summary>
    private static async Task<string?> Core(HostProcess host, string state)
    {
        var (_, body) = await host.HealthOnce(
            health => Find(health) is { } check && check.TryGetProperty("state", out var value) && value.GetString() == state, TimeSpan.FromSeconds(20));
        using var document = JsonDocument.Parse(body);
        return Find(document.RootElement)?.GetRawText();
    }

    private static JsonElement? Find(JsonElement health) =>
        health.GetProperty("checks").EnumerateArray().Cast<JsonElement?>().SingleOrDefault(check => check!.Value.GetProperty("name").GetString() == "core:business-date");

    private static async Task<string> Ask(HttpClient listener, string path, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await listener.PostAsync(path, content);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<string> Read(HttpClient listener, string path)
    {
        using var response = await listener.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
        return body;
    }

    /// <summary>What a route gives, once it is as expected, or after 30 seconds.</summary>
    private static async Task<string> Once(HttpClient listener, string path, Func<string, bool> expected)
    {
        for (var n = 0; ; n++)
        {
            var body = await Read(listener, path);
            if (expected(body) || n == 150)
            {
                return body;
            }

            await Task.Delay(200);
        }
    }

    private static string? Text(string body, string field)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty(field, out var value) ? value.GetString() : null;
    }
}
