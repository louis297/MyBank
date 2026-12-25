using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>CL7 R22: bank-api posts to the accounts of the new core at the operator listener, and both hosts keep what was posted.</summary>
public sealed class AccountPostingTests
{
    private const string GlAccounts = "/operator/core/gl-accounts";
    private const string Credits = "/operator/core/credits";
    private const string Debits = "/operator/core/debits";
    private const string Transfers = "/operator/core/transfers";
    private const string Reversals = "/operator/core/reversals";
    private const string Aroha = "99-0001-0500007-000";
    private const string ArohaInDollars = "99-0001-0500015-000";
    private const string Kauri = "99-0001-0500023-000";

    [Test]
    public async Task Money_is_posted_to_accounts_moved_and_moved_back_through_bank_api_over_a_close()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        await OpenWithSettlement(listener, database);

        var first = await Posted(listener, Credits, OfAnAccount("OP-credit-1", Aroha, "500.00"), "2027-03-01");
        await Posted(listener, Credits, OfAnAccount("OP-credit-2", ArohaInDollars, "300.00", "USD"), "2027-03-01");
        await Posted(listener, Credits, OfAnAccount("OP-credit-3", Kauri, "50.00"), "2027-03-01");
        var transfer = await Posted(listener, Transfers, Between("OP-transfer-1", Aroha, Kauri, "200.00"), "2027-03-01");
        await Holds("300.00", "300.00", "250.00");
        Assert.That(await Balance(listener, $"{GlAccounts}/2010-NZD"), Is.EqualTo("550.00"));

        Assert.That(
            await Ask(listener, Debits, OfAnAccount("OP-debit-1", Aroha, "300.01")),
            Is.EqualTo("""{"outcome":"refused","reasonKind":"business","reason":"insufficientFunds","availableBalance":{"amount":"300.00","currency":"NZD"}}"""));
        Assert.That(
            await Ask(listener, Credits, OfAnAccount("OP-credit-4", Aroha, "1.00", "USD")),
            Is.EqualTo($$"""{"outcome":"refused","reasonKind":"business","reason":"wrongCurrency","accountNumber":"{{Aroha}}","currency":"NZD"}"""));
        var again = await Ask(listener, Credits, OfAnAccount("OP-credit-1", Aroha, "500.00"));
        Assert.That((Text(again, "outcome"), Text(again, "postingId")), Is.EqualTo(("alreadyPosted", first)), again);
        await Holds("300.00", "300.00", "250.00");

        var reversal = await Posted(listener, Reversals, $$"""{ "postingReference": "OP-transfer-1-undo", "reversesPostingId": "{{transfer}}" }""", "2027-03-01");
        await Holds("500.00", "300.00", "50.00");
        Assert.That(await Sides(listener, Aroha), Is.EqualTo(new[] { "credit", "debit", "credit" }));
        Assert.That(Text(await Read(listener, $"/operator/core/postings/{transfer}"), "reversedByPostingId"), Is.EqualTo(reversal));
        Assert.That(await Balance(listener, $"{GlAccounts}/2010-NZD"), Is.EqualTo("550.00"));

        await Ask(listener, "/operator/core/closed-business-dates", """{ "businessDate": "2027-03-01" }""");
        await Once(listener, "/operator/core/business-date", body => Text(body, "businessDate") == "2027-03-02");
        await Posted(listener, Credits, OfAnAccount("OP-credit-5", Aroha, "1.00"), "2027-03-02");

        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);

        async Task Holds(params string[] balances)
        {
            foreach (var (account, balance) in new[] { Aroha, ArohaInDollars, Kauri }.Zip(balances))
            {
                Assert.That(await Balance(listener, $"{Accounts}/{account}"), Is.EqualTo(balance), account);
            }
        }
    }

    [Test]
    public async Task Balances_and_lines_are_as_they_were_when_the_hosts_start_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        string[] paths = [.. new[] { Aroha, ArohaInDollars, Kauri }.SelectMany(account => new[] { $"{Accounts}/{account}", $"{Accounts}/{account}/lines/0" })];
        List<string> before = [];
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = Listener(operatorPort);
            await OpenWithSettlement(listener, database);
            await Posted(listener, Credits, OfAnAccount("OP-credit-1", Aroha, "500.00"), "2027-03-01");
            await Posted(listener, Transfers, Between("OP-transfer-1", Aroha, Kauri, "200.00"), "2027-03-01");
            foreach (var path in paths)
            {
                before.Add(await Read(listener, path));
            }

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
        List<string> after = [];
        foreach (var path in paths)
        {
            after.Add(await Read(again, path));
        }

        Assert.That(after, Is.EqualTo(before));
        await Posted(again, Debits, OfAnAccount("OP-debit-1", Aroha, "300.00"), "2027-03-01");
        using var last = JsonDocument.Parse(await Read(again, $"{Accounts}/{Aroha}/lines/2"));
        Assert.That(last.RootElement.GetProperty("lines").EnumerateArray().Select(line => line.GetProperty("lineNumber").GetInt64()), Is.EqualTo(new[] { 3 }));
        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>Opens the customers and the accounts of <see cref="NewCoreHosts.OpenTheFirst"/>, and a settlement account in each currency.</summary>
    private static async Task OpenWithSettlement(HttpClient listener, TestDatabase database)
    {
        await OpenTheFirst(listener);
        foreach (var currency in new[] { "NZD", "USD" })
        {
            var opened = await Ask(
                listener,
                GlAccounts,
                $$"""{ "glAccountNumber": "1010-{{currency}}", "name": "Settlement ({{currency}})", "glAccountType": "asset", "currency": "{{currency}}", "hasSubledger": false }""");
            Assert.That(opened, Is.EqualTo("""{"outcome":"opened"}"""), currency);
        }
    }

    /// <summary>Asks for a posting, holds that it was posted on the business date, and gives its posting id.</summary>
    private static async Task<string?> Posted(HttpClient listener, string path, string body, string date)
    {
        var answer = await Ask(listener, path, body);
        Assert.That((Text(answer, "outcome"), Text(answer, "bookingDate"), Text(answer, "valueDate")), Is.EqualTo(("posted", date, date)), $"{body} {answer}");
        return Text(answer, "postingId");
    }

    /// <summary>A credit or a debit of an account, with the settlement account of the currency as its other side.</summary>
    private static string OfAnAccount(string reference, string account, string amount, string currency = "NZD") =>
        $$$"""{ "postingReference": "{{{reference}}}", "accountNumber": "{{{account}}}", "amount": { "amount": "{{{amount}}}", "currency": "{{{currency}}}" }, "glAccountNumber": "1010-{{{currency}}}" }""";

    private static string Between(string reference, string from, string to, string amount) =>
        $$$"""{ "postingReference": "{{{reference}}}", "fromAccountNumber": "{{{from}}}", "toAccountNumber": "{{{to}}}", "amount": { "amount": "{{{amount}}}", "currency": "NZD" } }""";

    private static async Task<string?> Balance(HttpClient listener, string path)
    {
        using var document = JsonDocument.Parse(await Read(listener, path));
        return document.RootElement.GetProperty("balance").GetProperty("amount").GetString();
    }

    private static async Task<IReadOnlyList<string?>> Sides(HttpClient listener, string account)
    {
        using var document = JsonDocument.Parse(await Read(listener, $"{Accounts}/{account}/lines/0"));
        return [.. document.RootElement.GetProperty("lines").EnumerateArray().Select(line => line.GetProperty("side").GetString())];
    }
}
