using System.Net;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>PE1 R22: both hosts compose products, and bank-api serves them at the operator listener.</summary>
public sealed class ProductsTests
{
    private const string BusinessDate = "/operator/core/business-date";

    /// <summary>The five products of the local run (R25), each with its request.</summary>
    private static readonly (string Code, string Body)[] Five =
    [
        ("SNZD", Interest("SNZD", "Savings account (NZD)", "NZD", ("0.00", "3.65"))),
        ("SUSD", Interest("SUSD", "Savings account (USD)", "USD", ("0.00", "1.825"))),
        ("CNZD", Plain("CNZD", "Corporate account (NZD)", "NZD")),
        ("CUSD", Plain("CUSD", "Corporate account (USD)", "USD")),
        ("TNZD", Interest("TNZD", "Tiered savings account (NZD)", "NZD", ("0.00", "1.825"), ("10000.00", "3.65"), ("50000.00", "5.475"))),
    ];

    [Test]
    public async Task Products_are_opened_and_an_account_runs_under_one_and_changed_rates_hold_from_their_date()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);

        await OpenTheFiveAndTwoAccounts(listener);

        foreach (var (code, _) in Five)
        {
            var product = await Read(listener, $"{Products}/{code}");
            Assert.That((Text(product, "outcome"), Text(product, "productCode"), Text(product, "openedDate"), Text(product, "openedBy")), Is.EqualTo(("found", code, "2027-03-01", "ana")));
            var (expense, payable) = code[0] == 'C' ? (null, null) : ($"5010-{code[1..]}", $"2020-{code[1..]}");
            Assert.That((Text(product, "interestExpenseGlAccountNumber"), Text(product, "interestPayableGlAccountNumber")), Is.EqualTo((expense, payable)), code);
        }

        foreach (var (account, code, currency) in new[] { ("99-0001-0500007-000", "SNZD", "NZD"), ("99-0001-0500015-000", "CUSD", "USD") })
        {
            var read = await Read(listener, $"{Accounts}/{account}");
            Assert.That((Text(read, "productCode"), Text(read, "currency"), Text(read, "glAccountNumber")), Is.EqualTo((code, currency, $"2010-{currency}")));
        }

        Assert.That(await ChangeTheRates(listener), Is.EqualTo("""{"outcome":"changed","rateSetNumber":2}"""), api.Output);
        foreach (var (date, next) in new[] { ("2027-03-01", "2027-03-02"), ("2027-03-02", "2027-03-03") })
        {
            await Ask(listener, "/operator/core/closed-business-dates", $$"""{ "businessDate": "{{date}}" }""");
            Assert.That(Text(await Once(listener, BusinessDate, body => Text(body, "businessDate") == next), "businessDate"), Is.EqualTo(next), worker.Output);
        }

        Assert.That(RateSetNumber(await Read(listener, $"{Products}/SNZD/rates/2027-03-02")), Is.EqualTo(1));
        Assert.That(RateSetNumber(await Read(listener, $"{Products}/SNZD/rates/2027-03-03")), Is.EqualTo(2));
        foreach (var account in new[] { "99-0001-0500007-000", "99-0001-0500015-000" })
        {
            Assert.That(await Read(listener, $"{Accounts}/{account}"), Does.Contain("""
                "balance":{"amount":"0.00",
                """.Trim()), "nothing earns interest yet");
        }
    }

    [Test]
    public async Task Products_their_rate_sets_and_their_accounts_are_as_they_were_when_the_hosts_start_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        string[] paths = [Products, .. Five.Select(product => $"{Products}/{product.Code}"), $"{Accounts}/99-0001-0500007-000", $"{Accounts}/99-0001-0500015-000"];
        List<string> before = [];
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = Listener(operatorPort);
            await OpenTheFiveAndTwoAccounts(listener);
            Assert.That(await ChangeTheRates(listener), Is.EqualTo("""{"outcome":"changed","rateSetNumber":2}"""), api.Output);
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
        Assert.That(await ChangeTheRates(again), Is.EqualTo("""{"outcome":"alreadyChanged","rateSetNumber":2}"""), apiAgain.Output);
    }

    [Test]
    public async Task The_routes_of_products_are_served_at_the_operator_listener_alone()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        Assert.That(await Read(listener, Products), Is.EqualTo("""{"products":[]}"""));

        foreach (var host in new[] { api, worker })
        {
            foreach (var (method, path) in new[]
            {
                ("POST", Products), ("GET", Products), ("GET", $"{Products}/SNZD"), ("POST", $"{Products}/SNZD/rate-sets"), ("GET", $"{Products}/SNZD/rates/2027-03-01"),
            })
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                using var answer = await host.Client.SendAsync(request);
                Assert.That((answer.StatusCode, await answer.Content.ReadAsStringAsync()), Is.EqualTo((HttpStatusCode.NotFound, "")), $"{method} {path}");
            }
        }
    }

    /// <summary>
    /// Starts the new core on 2027-03-01 in fast-forward, with NZD and USD and deposits in each; opens the five products, and a customer with an
    /// account under SNZD and one under CUSD.
    /// </summary>
    private static async Task OpenTheFiveAndTwoAccounts(HttpClient listener)
    {
        await StartTheCore(listener);
        foreach (var (code, body) in Five)
        {
            Assert.That(await Ask(listener, Products, body), Is.EqualTo("""{"outcome":"opened"}"""), code);
        }

        foreach (var (path, body, answer) in new[]
        {
            (Customers, """{ "requestId": "customer-1", "customerKind": "person", "name": "Aroha Ngata" }""", """{"outcome":"opened","customerNumber":"C100001"}"""),
            (Accounts, Account("account-1", "C100001", "SNZD"), Opened("99-0001-0500007-000")),
            (Accounts, Account("account-2", "C100001", "CUSD"), Opened("99-0001-0500015-000")),
        })
        {
            Assert.That(await Ask(listener, path, body), Is.EqualTo(answer), body);
        }
    }

    /// <summary>Changes the rates of SNZD from 2027-03-03, always by the same request.</summary>
    private static Task<string> ChangeTheRates(HttpClient listener) => Ask(
        listener,
        $"{Products}/SNZD/rate-sets",
        """{ "requestId": "rates-1", "holdsFromDate": "2027-03-03", "tiers": [{ "fromAmount": { "amount": "0.00", "currency": "NZD" }, "annualRate": "4.38" }] }""");

    private static int RateSetNumber(string rates)
    {
        using var document = JsonDocument.Parse(rates);
        return document.RootElement.GetProperty("rateSetNumber").GetInt32();
    }

    private static string Interest(string code, string name, string currency, params (string From, string Rate)[] tiers)
    {
        var written = tiers.Select(tier => $$"""{ "fromAmount": { "amount": "{{tier.From}}", "currency": "{{currency}}" }, "annualRate": "{{tier.Rate}}" }""");
        return $$"""
            { "productCode": "{{code}}", "name": "{{name}}", "currency": "{{currency}}", "glAccountNumber": "2010-{{currency}}", "paysInterest": true, "interestExpenseGlAccountNumber": "5010-{{currency}}", "interestPayableGlAccountNumber": "2020-{{currency}}", "dayCount": "actual365", "tiers": [{{string.Join(", ", written)}}] }
            """;
    }
}
