using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>PE2 R34 and R35, PE6 R28 and PE4 R26: bank-worker accrues, pays and adjusts interest when it closes a business date, and bank-api serves the reads of it, pays off the cycle and writes off.</summary>
public sealed class InterestTests
{
    private const string Runs = "/operator/core/eod-runs";
    private const string Payments = "/operator/core/interest-payments";
    private const string WriteOffs = "/operator/core/interest-write-offs";
    private const string Comparison = "/operator/core/interest-comparison";
    private const string TaxReports = "/operator/core/tax-reports";
    private const string Account1 = "99-0001-0500007-000";

    /// <summary>A month of accruals is paid by the close of the first of the next month.</summary>
    [Test]
    public async Task A_month_is_accrued_and_paid_by_bank_worker_and_read_through_bank_api()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        await OpenAnAccountThatHolds(listener, "1940.71");

        await Ask(listener, "/operator/core/closed-business-dates", """{ "businessDate": "2026-12-01" }""");

        // Thirty-one business dates, one after the other, and on a busy machine a close takes some seconds.
        var stands = await Once(listener, "/operator/core/business-date", body => Text(body, "businessDate") == "2026-12-02", seconds: 180);
        Assert.That(Text(stands, "businessDate"), Is.EqualTo("2026-12-02"), worker.Output);

        using var run = JsonDocument.Parse(await Read(listener, $"{Runs}/2026-12-01"));
        Assert.That(
            run.RootElement.GetProperty("steps").EnumerateArray().Select(step => (Field(step, "step"), Field(step, "state"), step.GetProperty("counted").GetInt64())),
            Is.EqualTo(new[] { ("payInterest", "ended", 1L), ("accrueInterest", "ended", 1L), ("adjustInterest", "ended", 0L), ("makeDormant", "ended", 0L), ("proveBooks", "ended", 0L) }));

        using var payments = JsonDocument.Parse(await Read(listener, $"{Accounts}/{Account1}/interest-payments/0"));
        var payment = payments.RootElement.GetProperty("interestPayments").EnumerateArray().Single();
        Assert.That(
            (Field(payment, "businessDate"), Amount(payment, "accruedInterest"), Amount(payment, "amount"), Field(payment, "occasion"), Field(payment, "paidBy")),
            Is.EqualTo(("2026-12-01", "5.82213000", "5.82", "cycle", "eod")));
        var tax = payment.GetProperty("tax");
        Assert.That((Field(tax, "treatment"), Field(tax, "rate"), Amount(tax, "amount"), Amount(payment, "netAmount")), Is.EqualTo(("noTaxNumber", "45", "2.62", "3.20")));
        Assert.That((await Accrued(listener, "2026-11-01"), await Accrued(listener, "2026-12-01")), Is.EqualTo(("0.19407100", "0.19439100")), "the customer gave no tax number, and 2.62 was withheld from the 5.82");

        using var interest = JsonDocument.Parse(await Read(listener, $"{Accounts}/{Account1}/interest"));
        Assert.That(Field(interest.RootElement, "outcome"), Is.EqualTo("found"));
        Assert.That(Text(await Read(listener, Comparison), "interest"), Is.EqualTo("agree"));

        using var report = JsonDocument.Parse(await Read(listener, $"{TaxReports}/NZD/2026-12/2026-12"));
        Assert.That(
            (Amount(report.RootElement, "interest"), Amount(report.RootElement, "taxWithheld"), Amount(report.RootElement, "taxInGl"), Field(report.RootElement, "tax")),
            Is.EqualTo(("5.82", "2.62", "2.62", "agree")));
        using var lines = JsonDocument.Parse(await Read(listener, $"{TaxReports}/NZD/2026-12/2026-12/lines/0"));
        var line = lines.RootElement.GetProperty("lines").EnumerateArray().Single();
        Assert.That((Field(line, "accountNumber"), Field(line, "customerName"), Amount(line, "taxWithheld")), Is.EqualTo((Account1, "Aroha Ngata", "2.62")));

        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>PE4 R26: bank-api sets the tax data of a customer, and reads it back.</summary>
    [Test]
    public async Task A_customer_is_given_tax_data_through_bank_api_and_the_tax_of_a_month_with_no_payment_is_zero()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = Listener(operatorPort);
        await OpenAnAccountThatHolds(listener, "1940.71");
        const string Hana = $"{Customers}/C100002";
        await Ask(listener, Customers, """{ "requestId": "customer-2", "customerKind": "person", "name": "Hana Moana" }""");

        var set = await Ask(
            listener, $"{Hana}/tax-data", """{ "requestId": "tax-1", "holdsFromDate": "2026-11-01", "taxNumber": "49098576", "chosenRate": "30", "exempt": false }""");

        Assert.That(set, Is.EqualTo("""{"outcome":"set","taxDataNumber":1}"""));
        using var taxData = JsonDocument.Parse(await Read(listener, $"{Hana}/tax-data"));
        Assert.That((Field(taxData.RootElement, "taxRule"), Field(taxData.RootElement, "treatment"), Field(taxData.RootElement, "rate")), Is.EqualTo(("nzRwt", "chosenRate", "30")));
        Assert.That(Field(taxData.RootElement.GetProperty("taxData")[0], "taxNumber"), Is.EqualTo("49098576"));
        using var report = JsonDocument.Parse(await Read(listener, $"{TaxReports}/NZD/2026-11/2026-11"));
        Assert.That(
            (Amount(report.RootElement, "taxWithheld"), Field(report.RootElement.GetProperty("glAccounts")[0], "glAccountNumber"), Field(report.RootElement, "tax")),
            Is.EqualTo(("0.00", "2030-NZD", "agree")));
        Assert.That(api.Output, Does.Not.Contain("49098576"), "a tax number is personal data");
    }

    /// <summary>The first example of PE6: a credit on the 20th that counts from the 15th. The close of the 20th adjusts the interest of five days.</summary>
    [Test]
    public async Task A_credit_with_an_earlier_value_date_adjusts_the_interest_of_the_days_before_it()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        await OpenAnAccountThatHolds(listener, "1940.71");
        await CloseTo("2026-11-19", "2026-11-20");

        await Post(listener, "credits", "OP-credit-2", "1000.00", valueDate: "2026-11-15");
        await CloseTo("2026-11-20", "2026-11-21");

        using var run = JsonDocument.Parse(await Read(listener, $"{Runs}/2026-11-20"));
        Assert.That(
            run.RootElement.GetProperty("steps").EnumerateArray().Select(step => (Field(step, "step"), Field(step, "state"), step.GetProperty("counted").GetInt64())),
            Is.EqualTo(new[] { ("payInterest", "ended", 0L), ("accrueInterest", "ended", 1L), ("adjustInterest", "ended", 1L), ("makeDormant", "ended", 0L), ("proveBooks", "ended", 0L) }));
        Assert.That(
            await Read(listener, $"{Accounts}/{Account1}/interest-adjustments/2026-11-01"),
            Is.EqualTo($$$"""{"outcome":"found","accountNumber":"{{{Account1}}}","interestAdjustments":[{"businessDate":"2026-11-20","amount":{"amount":"0.50000000","currency":"NZD"},"firstValueDate":"2026-11-15"}],"more":false}"""));
        using var page = JsonDocument.Parse(await Read(listener, $"{Accounts}/{Account1}/interest-adjustments/2026-11-20/days/2026-11-01"));
        Assert.That(
            page.RootElement.GetProperty("days").EnumerateArray().Select(day => (Field(day, "date"), Amount(day, "balanceBefore"), Amount(day, "balanceAfter"), Amount(day, "amount"))),
            Is.EqualTo(Enumerable.Range(15, 5).Select(day => ($"2026-11-{day}", "1940.71", "2940.71", "0.10000000"))));
        Assert.That(
            await Read(listener, $"{Accounts}/{Account1}/interest-write-offs/0"),
            Is.EqualTo($$"""{"outcome":"found","accountNumber":"{{Account1}}","interestWriteOffs":[],"more":false}"""));
        Assert.That(
            await Ask(listener, WriteOffs, $$$"""{ "accountNumber": "{{{Account1}}}", "expectedAmount": { "amount": "1.00", "currency": "NZD" }, "reason": "Nothing" }"""),
            Is.EqualTo("""{"outcome":"nothingToWriteOff"}"""));
        Assert.That(Text(await Read(listener, Comparison), "interest"), Is.EqualTo("agree"));

        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);

        async Task CloseTo(string last, string next)
        {
            await Ask(listener, "/operator/core/closed-business-dates", $$"""{ "businessDate": "{{last}}" }""");
            var stands = await Once(listener, "/operator/core/business-date", body => Text(body, "businessDate") == next, seconds: 180);
            Assert.That(Text(stands, "businessDate"), Is.EqualTo(next), worker.Output);
        }
    }

    [Test]
    public async Task An_account_is_paid_off_the_cycle_and_then_closed_through_bank_api()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, operatorPort);
        await using var worker = StartWorker(database);
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = Listener(operatorPort);
        await OpenAnAccountThatHolds(listener, "1940.71");
        await Ask(listener, "/operator/core/closed-business-dates", """{ "businessDate": "2026-11-01" }""");
        await Once(listener, "/operator/core/business-date", body => Text(body, "businessDate") == "2026-11-02");
        await Post(listener, "debits", "OP-debit-1", "1940.71");

        Assert.That(Text(await Close("close-1"), "reason"), Is.EqualTo("accruedInterest"));
        var paid = await Ask(listener, Payments, $$"""{ "accountNumber": "{{Account1}}" }""");
        Assert.That(Text(paid, "outcome"), Is.EqualTo("paid"), paid);
        Assert.That(paid, Does.Contain("\"netAmount\":{\"amount\":\"0.10\",\"currency\":\"NZD\"}"), "the customer gave no tax number, and 0.09 was withheld from the 0.19");
        await Post(listener, "debits", "OP-debit-2", "0.10");
        Assert.That(Text(await Close("close-2"), "outcome"), Is.EqualTo("changed"));

        Assert.That(Text(await Read(listener, $"{Accounts}/{Account1}"), "accountState"), Is.EqualTo("closed"));
        Assert.That(Text(await Read(listener, Comparison), "interest"), Is.EqualTo("agree"));
        Assert.That(await InterestBooks.Problems(database), Is.Empty);

        Task<string> Close(string requestId) => Ask(
            listener,
            "/operator/core/account-state-changes",
            $$"""{ "requestId": "{{requestId}}", "accountNumber": "{{Account1}}", "accountState": "closed", "reason": "The customer asked for it" }""");
    }

    /// <summary>Starts the new core on 2026-11-01, opens an account under a product that pays 3.65 percent, and credits it.</summary>
    private static async Task OpenAnAccountThatHolds(HttpClient listener, string amount)
    {
        await StartTheCore(listener, "2026-11-01");
        foreach (var (path, body, answer) in new[]
        {
            ("/operator/core/gl-accounts", """{ "glAccountNumber": "1010-NZD", "name": "Settlement (NZD)", "glAccountType": "asset", "currency": "NZD", "hasSubledger": false }""", """{"outcome":"opened"}"""),
            (Products, Interest("SNZD", "Savings account (NZD)", "NZD", ("0.00", "3.65")), """{"outcome":"opened"}"""),
            (Customers, """{ "requestId": "customer-1", "customerKind": "person", "name": "Aroha Ngata" }""", """{"outcome":"opened","customerNumber":"C100001"}"""),
            (Accounts, Account("account-1", "C100001", "SNZD"), Opened(Account1)),
        })
        {
            Assert.That(await Ask(listener, path, body), Is.EqualTo(answer), body);
        }

        await Post(listener, "credits", "OP-credit-1", amount);
    }

    private static async Task Post(HttpClient listener, string route, string reference, string amount, string? valueDate = null)
    {
        var posted = await Ask(
            listener,
            $"/operator/core/{route}",
            $$"""{ "postingReference": "{{reference}}", "accountNumber": "{{Account1}}", "amount": { "amount": "{{amount}}", "currency": "NZD" }, "glAccountNumber": "1010-NZD"{{(valueDate is null ? string.Empty : $", \"valueDate\": \"{valueDate}\"")}} }""");
        Assert.That(Text(posted, "outcome"), Is.EqualTo("posted"), posted);
    }

    /// <summary>The amount of the first accrual of the account from a business date on, which is that of the date.</summary>
    private static async Task<string?> Accrued(HttpClient listener, string date)
    {
        using var page = JsonDocument.Parse(await Read(listener, $"{Accounts}/{Account1}/accruals/{date}"));
        var accrual = page.RootElement.GetProperty("accruals")[0];
        Assert.That(Field(accrual, "businessDate"), Is.EqualTo(date));
        return Amount(accrual, "amount");
    }

    private static string? Amount(JsonElement element, string name) => Field(element.GetProperty(name), "amount");

    private static string? Field(JsonElement element, string name) => element.GetProperty(name).GetString();
}
