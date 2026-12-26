using System.Net;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>CL2 R17, and CL7 R22, CL4 R15, CL5 R23, PE2 R34 and PE5 R18 for their paths: both hosts compose customers and accounts, and bank-api serves them at the operator listener.</summary>
public sealed class AccountsTests
{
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

        Assert.That(await Ask(listener, Accounts, Account("account-4", "C100002", "CUSD")), Is.EqualTo(Opened("99-0001-0500031-000")), api.Output);
        Assert.That(Text(await Read(listener, $"{Accounts}/99-0001-0500031-000"), "openedDate"), Is.EqualTo("2027-03-02"), worker.Output);
        Assert.That(await Ask(listener, Accounts, Account("account-1", "C100001", "CNZD")), Is.EqualTo("""{"outcome":"alreadyOpened","accountNumber":"99-0001-0500007-000"}"""));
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
        Assert.That(await Ask(again, Accounts, Account("account-4", "C100001", "CNZD")), Is.EqualTo(Opened("99-0001-0500031-000")), apiAgain.Output);
    }

    [Test]
    public async Task The_routes_of_the_new_cores_books_and_accounts_are_served_at_the_operator_listener_alone()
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
            foreach (var (method, path) in new[]
            {
                ("POST", Customers), ("GET", $"{Customers}/C100001"), ("POST", Accounts), ("GET", $"{Accounts}/99-0001-0500007-000"),
                ("POST", "/operator/core/credits"), ("POST", "/operator/core/debits"), ("POST", "/operator/core/transfers"), ("GET", $"{Accounts}/99-0001-0500007-000/lines/0"),
                ("GET", $"{Accounts}/99-0001-0500007-000/balances/2027-03-01"), ("GET", $"{Accounts}/99-0001-0500007-000/balances/2027-03-01/closed-business-dates/2027-03-01"),
                ("POST", "/operator/core/holds"), ("POST", "/operator/core/released-holds"), ("GET", $"{Accounts}/99-0001-0500007-000/holds"),
                ("POST", "/operator/core/account-freezes"), ("POST", "/operator/core/lifted-account-freezes"), ("POST", "/operator/core/account-state-changes"),
                ("GET", $"{Accounts}/99-0001-0500007-000/state-changes/0"),
                ("GET", "/operator/core/trial-balance"), ("GET", "/operator/core/trial-balance/closed-business-dates/2027-03-01"),
                ("GET", "/operator/core/subledger-comparison"), ("POST", "/operator/core/proof-runs"), ("GET", "/operator/core/proof-runs/0"),
                ("GET", "/operator/core/eod-runs/2027-03-01"), ("GET", $"{Accounts}/99-0001-0500007-000/interest"),
                ("GET", $"{Accounts}/99-0001-0500007-000/accruals/2027-03-01"), ("GET", $"{Accounts}/99-0001-0500007-000/interest-payments/0"),
                ("POST", "/operator/core/interest-payments"), ("GET", "/operator/core/interest-comparison"),
                ("GET", $"{Accounts}/99-0001-0500007-000/interest-adjustments/2027-03-01"),
                ("GET", $"{Accounts}/99-0001-0500007-000/interest-adjustments/2027-03-02/days/2027-03-01"),
                ("GET", $"{Accounts}/99-0001-0500007-000/interest-write-offs/0"), ("POST", "/operator/core/interest-write-offs"),
                ("POST", $"{Customers}/C100001/tax-data"), ("GET", $"{Customers}/C100001/tax-data"),
                ("GET", "/operator/core/tax-reports/NZD/2027-03/2027-03"), ("GET", "/operator/core/tax-reports/NZD/2027-03/2027-03/lines/0"),
                ("GET", $"{Customers}/C100001/single-customer-view"), ("GET", "/operator/core/single-customer-views/C000000"),
            })
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), path);
                using var answer = await host.Client.SendAsync(request);
                Assert.That((answer.StatusCode, await answer.Content.ReadAsStringAsync()), Is.EqualTo((HttpStatusCode.NotFound, "")), $"{method} {path}");
            }
        }
    }
}
