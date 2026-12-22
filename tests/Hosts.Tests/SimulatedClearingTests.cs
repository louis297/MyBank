using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using MyBank.FineractStandIn;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH5 R33 and R34, and CH6 R35 and R36: bank-api takes an operator's requests of simulated clearing, and bank-worker carries them out.</summary>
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
        var entry = (await Entries(api, 1))[0];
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

    [Test]
    public async Task A_recall_is_debited_in_Fineract_and_shows_in_the_feed_with_no_window()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database).WithFineract(standIn), operatorPort);
        await using var worker = StartWorker(Variables.Of(database).WithFineract(standIn));
        Assert.That(await api.WaitUntilAlive() && await worker.WaitUntilAlive(), Is.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        var recall = await RecallOfAnArrived(listener, worker);

        Assert.That(await Ask(listener, "recalls", recall), Is.EqualTo("""{"outcome":"recalled"}"""), api.Output);

        var withdrawal = account.Transactions[^1];
        Assert.That((account.Transactions.Count, withdrawal.Amount), Is.EqualTo((2, 250m)));
        Assert.That(withdrawal.ExternalId, Does.Match("^MB-[0-9a-f]{32}$"));
        var entries = await Entries(api, 2);
        Assert.That(
            (entries[1].GetProperty("direction").GetString(), entries[1].GetProperty("returnOf").GetString(), entries[1].GetProperty("returnReason").GetString()),
            Is.EqualTo(("DBIT", entries[0].GetProperty("entryId").GetString(), "FOCR")));
        Assert.That(entries[1].TryGetProperty("endToEndId", out _), Is.False);
        Assert.That(api.Output + worker.Output, Does.Not.Contain("Aroha").And.Not.Contain("INV 20417").And.Not.Contain(OperatorSecret));
    }

    [Test]
    public async Task A_return_instruction_is_debited_in_Fineract_and_shows_in_the_feed_with_no_window()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database).WithFineract(standIn), operatorPort);
        await using var worker = StartWorker(Variables.Of(database).WithFineract(standIn));
        Assert.That(await api.WaitUntilAlive() && await worker.WaitUntilAlive(), Is.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        await RecallOfAnArrived(listener, worker);
        var credit = (await Entries(api, 1))[0].GetProperty("entryId").GetString()!;

        Assert.That(await SendBack(api, credit), Does.Contain("\"answer\":\"accepted\""), api.Output);

        var withdrawal = account.Transactions[^1];
        Assert.That((account.Transactions.Count, withdrawal.Amount), Is.EqualTo((2, 250m)));
        Assert.That(withdrawal.ExternalId, Does.Match("^MB-[0-9a-f]{32}$"));
        var debit = (await Entries(api, 2))[1];
        Assert.That(
            (debit.GetProperty("direction").GetString(), debit.GetProperty("returnOf").GetString(), debit.GetProperty("returnReason").GetString(), debit.GetProperty("endToEndId").GetString()),
            Is.EqualTo(("DBIT", credit, "MS02", "ret-1")));
        Assert.That(api.Output + worker.Output, Does.Not.Contain("Aroha").And.Not.Contain("INV 20417").And.Not.Contain(Secret));
    }

    [Test]
    public async Task With_no_backend_bank_api_takes_no_return_instruction_and_records_none()
    {
        await using var database = await WithAccount();
        await using var api = StartApi(Variables.Of(database), HostProcess.FreeLoopbackPort());
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);

        Assert.That(await SendBack(api, new string('0', 32)), Does.Contain("\"kind\":\"unavailable\""), api.Output);

        Assert.That(await Payments.Ids(database), Is.Empty);
    }

    [Test]
    public async Task A_recall_that_Fineract_did_not_answer_is_finished_by_bank_worker()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database).WithFineract(standIn), operatorPort);
        await using var worker = StartWorker(Variables.Of(database).WithFineract(standIn));
        Assert.That(await api.WaitUntilAlive() && await worker.WaitUntilAlive(), Is.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        var recall = await RecallOfAnArrived(listener, worker);

        standIn.GoAway();
        Assert.That(await Ask(listener, "recalls", recall), Does.Contain("\"kind\":\"unavailable\""), api.Output);
        Assert.That(account.Transactions, Has.Count.EqualTo(1), "nothing is booked yet");
        standIn.ComeBack();

        for (var n = 0; n < 150 && account.Transactions.Count < 2; n++)
        {
            await Task.Delay(200);
        }

        Assert.That(account.Transactions.Select(transaction => transaction.Amount), Is.EqualTo(new[] { 250m, 250m }), "completion asked, and no operator: " + worker.Output);
        Assert.That(await AskUntilThereIsAnOutcome(listener, recall), Is.EqualTo("""{"outcome":"recalled"}"""), api.Output);
        Assert.That(account.Transactions, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task With_no_backend_bank_api_recalls_nothing_and_records_no_recall()
    {
        await using var database = await WithAccount();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(Variables.Of(database), operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        var recall = Recall(await Injected(listener));

        Assert.That(await Ask(listener, "recalls", recall), Does.Contain("\"kind\":\"unavailable\""), api.Output);

        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM payments.Recall", connection);
        Assert.That(await command.ExecuteScalarAsync(), Is.Zero);
    }

    /// <summary>The body that recalls an inward payment whose credit a window has booked.</summary>
    private static async Task<string> RecallOfAnArrived(HttpClient listener, HostProcess worker)
    {
        var recall = Recall(await Injected(listener));
        await Ask(listener, "settlement-windows", """{ "requestId": "window-1" }""");
        Assert.That(await StateOnceItIs("settled", listener), Is.EqualTo("settled"), worker.Output);
        return recall;
    }

    private static async Task<string> Injected(HttpClient listener)
    {
        using var answer = JsonDocument.Parse(await Ask(listener, "inward-payments", Injection));
        return answer.RootElement.GetProperty("inwardPaymentId").GetString()!;
    }

    /// <summary>Sends the return instruction ret-1 for an entry of the account, and gives back the body of the answer.</summary>
    private static async Task<string> SendBack(HostProcess api, string returnOf)
    {
        api.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
        using var content = new StringContent($$"""{ "instructionId": "ret-1", "returnOf": "{{returnOf}}" }""", Encoding.UTF8, "application/json");
        using var response = await api.Client.PostAsync($"/v1/accounts/{Number}/return-instructions", content);
        return await response.Content.ReadAsStringAsync();
    }

    private static string Recall(string inwardPaymentId) => $$"""{ "requestId": "recall-1", "inwardPaymentId": "{{inwardPaymentId}}" }""";

    /// <summary>What the request is answered once that is an outcome, or after 30 seconds: completion may be at work on the recall.</summary>
    private static async Task<string> AskUntilThereIsAnOutcome(HttpClient listener, string recall)
    {
        for (var n = 0; ; n++)
        {
            var answer = await Ask(listener, "recalls", recall);
            if (answer.Contains("outcome", StringComparison.Ordinal) || n == 150)
            {
                return answer;
            }

            await Task.Delay(200);
        }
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
        variables["Payments__Completion__Interval"] = EverySecond;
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

    /// <summary>The entries of the feed, once it has so many, within 30 seconds.</summary>
    private static async Task<IReadOnlyList<JsonElement>> Entries(HostProcess api, int count)
    {
        api.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Secret);
        for (var n = 0; ; n++)
        {
            using var response = await api.Client.GetAsync($"/v1/accounts/{Number}/entries");
            var text = await response.Content.ReadAsStringAsync();
            using var body = JsonDocument.Parse(text);
            if (body.RootElement.TryGetProperty("entries", out var entries) && entries.GetArrayLength() >= count)
            {
                return [.. entries.EnumerateArray().Select(entry => entry.Clone())];
            }

            Assert.That(n, Is.LessThan(150), $"the feed has fewer than {count} entries: {text}");
            await Task.Delay(200);
        }
    }
}
