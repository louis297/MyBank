using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MyBank.FineractStandIn;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH5 R33 and R34: bank-api takes an operator's requests of simulated clearing, and bank-worker carries them out.</summary>
public sealed class SimulatedClearingTests
{
    private const string Number = "99-0001-0000002-000";
    private const string Secret = "hosts0123456789abcdefghijklmnopqrstu";
    private const string OperatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";
    private const string EverySecond = "00:00:01";

    private const string Injection =
        """
        { "requestId": "inward-1", "accountNumber": "99-0001-0000002-000", "amount": { "amount": "250.00", "currency": "NZD" },
          "payer": { "name": "Aroha Ngāta", "account": "12-3456-0123456-000" }, "reference": "INV 20417" }
        """;

    [Test]
    public async Task An_inward_payment_is_booked_in_Fineract_at_the_next_window_and_shows_in_the_feed()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database).WithFineract(standIn), operatorPort);
        await using var worker = StartWorker(Variables.Of(database).WithFineract(standIn));
        Assert.That(await api.WaitUntilAlive() && await worker.WaitUntilAlive(), Is.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);

        Assert.That(await Ask(listener, "inward-payments", Injection), Does.StartWith("""{"outcome":"recorded","inwardPaymentId":"""), api.Output);
        Assert.That(await Ask(listener, "settlement-windows", """{ "requestId": "window-1" }"""), Is.EqualTo("""{"outcome":"recorded","windowNumber":1}"""));

        Assert.That(await StateOnceItIs("settled", listener), Is.EqualTo("settled"), worker.Output);
        var deposit = account.Transactions.Single();
        Assert.That(deposit.ExternalId, Does.Match("^MB-[0-9a-f]{32}$"));
        Assert.That(deposit.Amount, Is.EqualTo(250m));
        var entry = await FirstEntry(api);
        Assert.That((entry.GetProperty("direction").GetString(), entry.GetProperty("counterparty").GetProperty("name").GetString()), Is.EqualTo(("CRDT", "Aroha Ngāta")));
        Assert.That(api.Output + worker.Output, Does.Not.Contain("Aroha").And.Not.Contain("INV 20417").And.Not.Contain(OperatorSecret));
    }

    [Test]
    public async Task With_no_backend_bank_api_records_what_an_operator_asks_and_bank_worker_carries_no_window_out()
    {
        await using var database = await WithAccount();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database), operatorPort);
        await using var worker = StartWorker(Variables.Of(database));
        Assert.That(await api.WaitUntilAlive() && await worker.WaitUntilAlive(), Is.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);

        Assert.That(await Ask(listener, "inward-payments", Injection), Does.StartWith("""{"outcome":"recorded","inwardPaymentId":"""), api.Output);
        Assert.That(await Ask(listener, "settlement-windows", """{ "requestId": "window-1" }"""), Is.EqualTo("""{"outcome":"recorded","windowNumber":1}"""));
        await Task.Delay(TimeSpan.FromSeconds(3));

        Assert.That(await State(listener), Is.EqualTo("requested"), worker.Output);
        Assert.That(worker.Output, Does.Contain("no settlement window is carried out"));
    }

    private static async Task<TestDatabase> WithAccount()
    {
        var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, Number, "NZD");
        await Feeds.Give(database, Number, "harbour-traders");
        return database;
    }

    private static HostProcess StartApi(Dictionary<string, string> variables, int operatorPort)
    {
        variables["Channels__StandInCredentials__harbour-traders"] = Secret;
        variables["Operator__Url"] = $"http://127.0.0.1:{operatorPort}";
        variables["Operator__Credentials__ana"] = OperatorSecret;
        return HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
    }

    private static HostProcess StartWorker(Dictionary<string, string> variables)
    {
        variables["Channels__Intake__Interval"] = EverySecond;
        variables["Payments__Clearing__Interval"] = EverySecond;
        return HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
    }

    private static async Task<string> Ask(HttpClient listener, string route, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await listener.PostAsync($"/operator/payments/{route}", content);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<string?> State(HttpClient listener)
    {
        using var response = await listener.GetAsync("/operator/payments/settlement-windows/1");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.TryGetProperty("state", out var state) ? state.GetString() : null;
    }

    /// <summary>The state of the window, once it is the one expected, or after 30 seconds.</summary>
    private static async Task<string?> StateOnceItIs(string expected, HttpClient listener)
    {
        for (var n = 0; ; n++)
        {
            var state = await State(listener);
            if (state == expected || n == 150)
            {
                return state;
            }

            await Task.Delay(200);
        }
    }

    /// <summary>The first entry of the feed, once it has one, within 30 seconds.</summary>
    private static async Task<JsonElement> FirstEntry(HostProcess api)
    {
        api.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
        for (var n = 0; ; n++)
        {
            using var response = await api.Client.GetAsync($"/v1/accounts/{Number}/entries");
            var text = await response.Content.ReadAsStringAsync();
            using var body = JsonDocument.Parse(text);
            if (body.RootElement.TryGetProperty("entries", out var entries) && entries.GetArrayLength() > 0)
            {
                return entries[0].Clone();
            }

            Assert.That(n, Is.LessThan(150), $"the feed has no entry: {text}");
            await Task.Delay(200);
        }
    }
}
