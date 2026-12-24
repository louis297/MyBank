using System.Net;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>CL2 R17: both hosts compose customers and accounts, and bank-api serves them at the operator listener.</summary>
public sealed class AccountsTests
{
    private const string Customers = "/operator/core/customers";
    private const string Accounts = "/operator/core/accounts";
    private const string BusinessDate = "/operator/core/business-date";

    [Test]
    public async Task Customers_and_accounts_are_opened_and_read_through_bank_api_on_each_business_date()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);

        await OpenTheFirst(listener);

        foreach (var (path, date) in new[]
        {
            ($"{Customers}/C100001", "2027-03-01"), ($"{Customers}/C100002", "2027-03-01"), ($"{Accounts}/99-0001-0500007-000", "2027-03-01"),
            ($"{Accounts}/99-0001-0500015-000", "2027-03-01"), ($"{Accounts}/99-0001-0500023-000", "2027-03-01"),
        })
        {
            var read = await Read(listener, path);
            Assert.That((Text(read, "outcome"), Text(read, "openedDate"), Text(read, "openedBy")), Is.EqualTo(("found", date, "ana")), read);
        }

        await Ask(listener, "/operator/core/closed-business-dates", """{ "businessDate": "2027-03-01" }""");
        await Once(listener, BusinessDate, body => Text(body, "businessDate") == "2027-03-02");

        Assert.That(await Ask(listener, Accounts, Account("account-4", "C100002", "USD")), Is.EqualTo(Opened("99-0001-0500031-000")), api.Output);
        Assert.That(Text(await Read(listener, $"{Accounts}/99-0001-0500031-000"), "openedDate"), Is.EqualTo("2027-03-02"), worker.Output);
        Assert.That(await Ask(listener, Accounts, Account("account-1", "C100001", "NZD")), Is.EqualTo("""{"outcome":"alreadyOpened","accountNumber":"99-0001-0500007-000"}"""));
    }

    [Test]
    public async Task Customers_and_accounts_are_as_they_were_when_the_hosts_start_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        string[] paths =
            [$"{Customers}/C100001", $"{Customers}/C100002", $"{Accounts}/99-0001-0500007-000", $"{Accounts}/99-0001-0500015-000", $"{Accounts}/99-0001-0500023-000"];
        List<string> before = [];
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = Listener(operatorPort);
            await OpenTheFirst(listener);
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
        Assert.That(await Ask(again, Accounts, Account("account-4", "C100001", "NZD")), Is.EqualTo(Opened("99-0001-0500031-000")), apiAgain.Output);
    }

    [Test]
    public async Task The_routes_of_customers_and_accounts_are_served_at_the_operator_listener_alone()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        Assert.That(await Read(listener, $"{Customers}/C100001"), Is.EqualTo("""{"outcome":"unknownCustomer"}"""));

        foreach (var host in new[] { api, worker })
        {
            foreach (var (method, path) in new[] { ("POST", Customers), ("GET", $"{Customers}/C100001"), ("POST", Accounts), ("GET", $"{Accounts}/99-0001-0500007-000") })
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                using var answer = await host.Client.SendAsync(request);
                Assert.That((answer.StatusCode, await answer.Content.ReadAsStringAsync()), Is.EqualTo((HttpStatusCode.NotFound, "")), $"{method} {path}");
            }
        }
    }

    /// <summary>
    /// Starts the new core on 2027-03-01 in fast-forward, with NZD and USD and deposits in each, and opens two customers: the first with an
    /// account in NZD and one in USD, the second with one in NZD.
    /// </summary>
    private static async Task OpenTheFirst(HttpClient listener)
    {
        await Ask(listener, "/operator/core/first-business-date", """{ "firstBusinessDate": "2027-03-01", "calendarMode": "fastForward" }""");
        foreach (var currency in new[] { "NZD", "USD" })
        {
            await Ask(listener, "/operator/core/ledger-currencies", $$"""{ "currency": "{{currency}}" }""");
            var opened = await Ask(
                listener,
                "/operator/core/gl-accounts",
                $$"""{ "glAccountNumber": "2010-{{currency}}", "name": "Customer deposits ({{currency}})", "glAccountType": "liability", "currency": "{{currency}}", "hasSubledger": true }""");
            Assert.That(opened, Is.EqualTo("""{"outcome":"opened"}"""), currency);
        }

        foreach (var (path, body, answer) in new[]
        {
            (Customers, """{ "requestId": "customer-1", "customerKind": "person", "name": "Aroha Ngata" }""", """{"outcome":"opened","customerNumber":"C100001"}"""),
            (Customers, """{ "requestId": "customer-2", "customerKind": "organisation", "name": "Kauri Timber Limited" }""", """{"outcome":"opened","customerNumber":"C100002"}"""),
            (Accounts, Account("account-1", "C100001", "NZD"), Opened("99-0001-0500007-000")),
            (Accounts, Account("account-2", "C100001", "USD"), Opened("99-0001-0500015-000")),
            (Accounts, Account("account-3", "C100002", "NZD"), Opened("99-0001-0500023-000")),
        })
        {
            Assert.That(await Ask(listener, path, body), Is.EqualTo(answer), body);
        }
    }

    private static string Account(string requestId, string customer, string currency) =>
        $$"""{ "requestId": "{{requestId}}", "customerNumber": "{{customer}}", "currency": "{{currency}}", "glAccountNumber": "2010-{{currency}}" }""";

    private static string Opened(string accountNumber) => $$"""{"outcome":"opened","accountNumber":"{{accountNumber}}"}""";
}
