using System.Net;
using System.Text;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH10 R44 and R45: what Fineract refuses, what waits for it, and the eight operator routes, end to end, with a stand-in.</summary>
public sealed class RefusalsAndReadsTests
{
    private const string Number = "99-0001-0000002-000";
    private const string Customer = "harbour-traders";
    private const string OperatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";
    private const string EverySecond = "00:00:01";

    private const string Payment =
        """
        { "instructionId": "pay-1", "amount": { "amount": "40.00", "currency": "NZD" },
          "payee": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" }, "reference": "Order 88" }
        """;

    [Test]
    public async Task A_payment_out_of_a_closed_account_is_rejected_and_a_credit_to_it_ends_refused()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        account.Close();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database).WithFineract(standIn), operatorPort);
        await using var worker = StartWorker(Variables.Of(database).WithFineract(standIn));
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        await api.LetIn(listener, Customer);

        for (var sent = 1; sent <= 2; sent++)
        {
            var (status, answer) = await Pay(api);
            Assert.That((status, Text(answer, "answer"), Text(answer, "rejectionReason")), Is.EqualTo((HttpStatusCode.OK, "rejected", "AC04")), answer);
        }

        Assert.That(account.Transactions, Is.Empty);

        var injected = await Ask(listener, "/operator/payments/inward-payments",
            """
            { "requestId": "inward-1", "accountNumber": "99-0001-0000002-000", "amount": { "amount": "250.00", "currency": "NZD" },
              "payer": { "name": "Aroha Ngata", "account": "12-3456-0123456-000" }, "reference": "INV 20417" }
            """);
        await Ask(listener, "/operator/payments/settlement-windows", """{ "requestId": "window-1" }""");
        var window = await Once(listener, "/operator/payments/settlement-windows/1", body => Text(body, "state") == "settled");

        using (var settled = JsonDocument.Parse(window))
        {
            Assert.That(
                (Text(window, "state"), settled.RootElement.GetProperty("bookings").GetInt32(), settled.RootElement.GetProperty("bookingsRefused").GetInt32()),
                Is.EqualTo(("settled", 1, 1)), worker.Output);
        }

        using var refused = JsonDocument.Parse(await Read(listener, "/operator/payments/refused-credits"));
        var credit = refused.RootElement.GetProperty("refused").EnumerateArray().Single();
        Assert.That(
            (credit.GetProperty("inwardPaymentId").GetString(), credit.GetProperty("reason").GetString()),
            Is.EqualTo((Text(injected, "inwardPaymentId"), "accountClosed")));
        Assert.That(account.Transactions, Is.Empty);
        foreach (var host in new[] { api, worker })
        {
            var (status, health) = await host.HealthOnce(body => Waiting(body) == "healthy");
            using var body = JsonDocument.Parse(health);
            Assert.That((status, Waiting(body.RootElement)), Is.EqualTo((HttpStatusCode.OK, "healthy")), host.Output);
        }
    }

    [Test]
    public async Task What_waits_for_Fineract_is_there_to_read_with_what_the_backend_last_said()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3)).Deposit(100m);
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database).WithFineract(standIn), operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        await api.LetIn(listener, Customer);
        standIn.GoAway();

        var (status, answer) = await Pay(api);
        Assert.That((status, Text(answer, "kind")), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")), answer);

        using var waiting = JsonDocument.Parse(await Once(listener, "/operator/payments/waiting-work", body => body.Contains("\"asked\"", StringComparison.Ordinal)));
        Assert.That(waiting.RootElement.GetProperty("instructions").GetInt32(), Is.EqualTo(1));
        var item = waiting.RootElement.GetProperty("waiting").EnumerateArray().Single();
        Assert.That(
            (item.GetProperty("kind").GetString(), item.GetProperty("instructionId").GetString(), item.GetProperty("accountNumber").GetString()),
            Is.EqualTo(("instruction", "pay-1", Number)));
        Assert.That(item.GetProperty("asked").GetProperty("times").GetInt32(), Is.GreaterThanOrEqualTo(1));
        Assert.That(item.GetProperty("asked").GetProperty("lastReason").GetString(), Is.Not.Empty);
    }

    [Test]
    public async Task With_no_backend_bank_api_answers_each_of_the_eight_routes()
    {
        await using var database = await WithAccount();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database), operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);

        Assert.That(await Read(listener, "/operator/channels/feeds"), Does.Contain(Number).And.Contain($"\"givenTo\":\"{Customer}\""));
        Assert.That(await Read(listener, "/operator/channels/corporate-customers"), Does.Contain(Number).And.Contain(Customer));
        Assert.That(await Read(listener, "/operator/payments/waiting-work"), Does.StartWith("{\"instructions\":0,"));
        Assert.That(await Read(listener, "/operator/payments/refused-credits"), Does.StartWith("{"));
        Assert.That(await Read(listener, $"/operator/payments/inward-payments/{new string('0', 32)}"), Is.EqualTo("""{"outcome":"unknownInwardPayment"}"""));
        Assert.That(
            await Ask(listener, $"/operator/channels/corporate-customers/{Customer}/withdrawn-accounts", $$"""{"requestId":"end-1","accountNumber":"{{Number}}","reason":"No longer theirs"}"""),
            Is.EqualTo("""{"outcome":"withdrawn"}"""));
        Assert.That(
            await Ask(listener, "/operator/channels/withdrawn-feeds", $$"""{"requestId":"feed-1","accountNumber":"{{Number}}","reason":"Started wrongly"}"""),
            Is.EqualTo("""{"outcome":"withdrawn"}"""));
        Assert.That(
            await Ask(listener, "/operator/channels/confirmed-business-dates", """{"businessDate":"2027-01-01"}"""),
            Is.EqualTo("""{"outcome":"notHeld"}"""));
    }

    private static async Task<TestDatabase> WithAccount()
    {
        var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, Number, "NZD");
        await Feeds.Give(database, Number, Customer);
        return database;
    }

    private static HostProcess StartApi(Dictionary<string, string> variables, int operatorPort)
    {
        variables["Operator__Url"] = $"http://127.0.0.1:{operatorPort}";
        variables["Operator__Credentials__ana"] = OperatorSecret;
        return HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
    }

    private static HostProcess StartWorker(Dictionary<string, string> variables)
    {
        variables["Channels__Intake__Interval"] = EverySecond;
        variables["Payments__Clearing__Interval"] = EverySecond;
        variables["Payments__Completion__Interval"] = EverySecond;
        return HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
    }

    private static async Task<(HttpStatusCode Status, string Body)> Pay(HostProcess api)
    {
        using var content = new StringContent(Payment, Encoding.UTF8, "application/json");
        using var response = await api.Client.PostAsync($"/v1/accounts/{Number}/payment-instructions", content);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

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

    private static string? Waiting(JsonElement health) =>
        health.GetProperty("checks").EnumerateArray().Single(check => check.GetProperty("name").GetString() == "payments:waiting").GetProperty("status").GetString();
}
