using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>PE7 R11 and R12: bank-api serves the single customer views, by the protection rule nzDcs, of what bank-worker has accrued.</summary>
public sealed class SingleCustomerViewTests
{
    private const string Account1 = "99-0001-0500007-000";
    private const string Account2 = "99-0001-0500015-000";

    /// <summary>The second customer of the table "The single customer view, by hand".</summary>
    [Test]
    public async Task The_view_of_a_customer_after_nine_closes_and_the_page_that_has_it()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        await OpenTheCustomer(listener);
        await Ask(listener, "/operator/core/closed-business-dates", """{ "businessDate": "2026-11-09" }""");
        var stands = await Once(listener, "/operator/core/business-date", body => Text(body, "businessDate") == "2026-11-10", seconds: 120);
        Assert.That(Text(stands, "businessDate"), Is.EqualTo("2026-11-10"), worker.Output);

        using var read = JsonDocument.Parse(await Read(listener, $"{Customers}/C100001/single-customer-view"));

        var view = read.RootElement;
        Assert.That(
            (Field(view, "outcome"), Field(view, "protectionRule"), Amount(view, "limit"), Field(view, "customerNumber"), Field(view, "customerName")),
            Is.EqualTo(("found", "nzDcs", "100000.00", "C100001", "Aroha Ngata")));
        Assert.That((Amount(view, "total"), Amount(view, "cover"), Amount(view, "excess"), view.GetProperty("protectedDeposits").GetInt32()), Is.EqualTo(("1826.64", "1826.64", "0.00", 1)));
        var (first, second) = (view.GetProperty("accounts")[0], view.GetProperty("accounts")[1]);
        Assert.That(
            (Field(first, "accountNumber"), Amount(first, "accruedInterest"), Field(first, "accruedThroughDate"), Amount(first, "protectedAmount")),
            Is.EqualTo((Account1, "1.64250000", "2026-11-09", "1826.64")));
        Assert.That(
            (Field(second, "accountNumber"), Amount(second, "accruedInterest"), second.GetProperty("protected").GetBoolean(), Field(second, "notProtectedReason")),
            Is.EqualTo((Account2, "0.45000000", false, "foreignCurrency")));

        using var page = JsonDocument.Parse(await Read(listener, "/operator/core/single-customer-views/C000000"));
        var its = page.RootElement.GetProperty("views").EnumerateArray().Single();
        Assert.That((Field(its, "customerNumber"), Amount(its, "total"), page.RootElement.GetProperty("more").GetBoolean()), Is.EqualTo(("C100001", "1826.64", false)));
        Assert.That(api.Output + worker.Output, Does.Not.Contain("Aroha"), "no log holds a name");

        using var run = JsonDocument.Parse(await Read(listener, "/operator/core/eod-runs/2026-11-09"));
        Assert.That(
            run.RootElement.GetProperty("steps").EnumerateArray().Select(step => Field(step, "step")),
            Is.EqualTo(new[] { "payInterest", "accrueInterest", "adjustInterest", "makeDormant", "proveBooks" }), "no step is added");
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>Starts the new core on 2026-11-01, and opens a customer with 1,825.00 under a product in NZD and USD 1,000.00 under one in USD.</summary>
    private static async Task OpenTheCustomer(HttpClient listener)
    {
        await StartTheCore(listener, "2026-11-01");
        foreach (var currency in new[] { "NZD", "USD" })
        {
            var opened = await Ask(
                listener,
                "/operator/core/gl-accounts",
                $$"""{ "glAccountNumber": "1010-{{currency}}", "name": "Settlement ({{currency}})", "glAccountType": "asset", "currency": "{{currency}}", "hasSubledger": false }""");
            Assert.That(opened, Is.EqualTo("""{"outcome":"opened"}"""), currency);
        }

        foreach (var (path, body, answer) in new[]
        {
            (Products, Interest("SNZD", "Savings account (NZD)", "NZD", ("0.00", "3.65")), """{"outcome":"opened"}"""),
            (Products, Interest("SUSD", "Savings account (USD)", "USD", ("0.00", "1.825")), """{"outcome":"opened"}"""),
            (Customers, """{ "requestId": "customer-1", "customerKind": "person", "name": "Aroha Ngata" }""", """{"outcome":"opened","customerNumber":"C100001"}"""),
            (Accounts, Account("account-1", "C100001", "SNZD"), Opened(Account1)),
            (Accounts, Account("account-2", "C100001", "SUSD"), Opened(Account2)),
        })
        {
            Assert.That(await Ask(listener, path, body), Is.EqualTo(answer), body);
        }

        foreach (var (account, amount, currency) in new[] { (Account1, "1825.00", "NZD"), (Account2, "1000.00", "USD") })
        {
            var posted = await Ask(
                listener,
                "/operator/core/credits",
                $$"""{ "postingReference": "OP-credit-{{currency}}", "accountNumber": "{{account}}", "amount": { "amount": "{{amount}}", "currency": "{{currency}}" }, "glAccountNumber": "1010-{{currency}}" }""");
            Assert.That(Text(posted, "outcome"), Is.EqualTo("posted"), posted);
        }
    }

    private static string? Amount(JsonElement element, string name) => Field(element.GetProperty(name), "amount");

    private static string? Field(JsonElement element, string name) => element.GetProperty(name).GetString();
}
