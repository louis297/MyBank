using System.Net;
using System.Text;
using System.Text.Json;
using MyBank.FineractStandIn;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH4 R47 and R48: both hosts compose the payments module, with a stand-in as Fineract and with no backend.</summary>
public sealed class PaymentInstructionTests
{
    private const string Number = "99-0001-0000002-000";
    private const string OperatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";
    private const string EverySecond = "00:00:01";
    private const string WaitingLimit = "00:00:02";

    [Test]
    public async Task An_instruction_is_debited_in_Fineract_and_shows_in_the_feed()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        var account = Funded(standIn);
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, standIn, operatorPort);
        await using var worker = StartWorker(database, standIn);
        Assert.That(await api.WaitUntilAlive() && await worker.WaitUntilAlive(), Is.True, api.Output + worker.Output);
        var secret = await LetIn(api, operatorPort);

        var (status, body) = await Send(api);

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), api.Output);
        Assert.That(body.GetProperty("answer").GetString(), Is.EqualTo("accepted"));
        var debit = account.Transactions.Single(transaction => transaction.ExternalId is not null);
        Assert.That(debit.ExternalId, Does.Match("^MB-[0-9a-f]{32}$"));
        Assert.That(debit.Amount, Is.EqualTo(600m));
        Assert.That(await EndToEndIds(api, entries: 2), Is.EqualTo(new[] { null, "pay-1" }), worker.Output);
        Assert.That(api.Output + worker.Output, Does.Not.Contain("Harbour").And.Not.Contain(secret).And.Not.Contain(Variables.FineractPassword));
    }

    [Test]
    public async Task With_no_backend_bank_api_says_that_it_takes_no_payment_instruction_and_records_none()
    {
        await using var database = await WithAccount();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, standIn: null, operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        await LetIn(api, operatorPort);
        using var health = await api.HealthOnceItAnswers(HttpStatusCode.OK);
        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK), api.Output);

        var (status, body) = await Send(api);

        Assert.That((status, body.GetProperty("kind").GetString()), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")), api.Output);
        Assert.That(await Payments.Ids(database), Is.Empty);
        Assert.That(api.Output.Split('\n').Where(line => line.Contains("warn:", StringComparison.Ordinal)), Has.Exactly(1).Contains("no payment instruction").And.Exactly(1).Contains("no return instruction"), api.Output);
    }

    [Test]
    public async Task An_instruction_that_Fineract_did_not_answer_is_completed_by_bank_worker()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        var account = Funded(standIn);
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, standIn, operatorPort);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        await LetIn(api, operatorPort);
        standIn.BookNextWriteAndGiveNoResponse();

        var (status, body) = await Send(api);
        Assert.That((status, body.GetProperty("kind").GetString()), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")), api.Output);

        await using var worker = StartWorker(database, standIn);
        Assert.That(await worker.WaitUntilAlive(), Is.True, worker.Output);
        var id = (await Payments.Ids(database)).Single();
        Assert.That(await Payments.StateOnceAnswered(database, id), Is.EqualTo("accepted by completion"), worker.Output);
        Assert.That(account.Transactions.Count(transaction => transaction.ExternalId is not null), Is.EqualTo(1));
    }

    /// <summary>CH7 R30 to R32: while the backend is away, both hosts show the instruction that waits too long, and answer 200.</summary>
    [Test]
    public async Task While_Fineract_is_away_both_hosts_show_the_instruction_that_waits_and_healthy_again_after()
    {
        await using var database = await WithAccount();
        await using var standIn = await Variables.StartStandIn();
        Funded(standIn);
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = StartApi(database, standIn, operatorPort);
        await using var worker = StartWorker(database, standIn);
        Assert.That(await api.WaitUntilAlive() && await worker.WaitUntilAlive(), Is.True, api.Output + worker.Output);
        await LetIn(api, operatorPort);
        standIn.GoAway();

        var (sent, body) = await Send(api);
        Assert.That((sent, body.GetProperty("kind").GetString()), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "unavailable")), api.Output);
        foreach (var host in new[] { api, worker })
        {
            var (status, health) = await host.HealthOnce(Waiting("degraded"), TimeSpan.FromSeconds(10));
            Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(health, Does.Contain("""{"name":"payments:waiting","status":"degraded","instructions":"1","recalls":"0","clearingBookings":"0","waitingSinceDateTime":""").And.Not.Contain(Number), host.Output);
        }

        standIn.ComeBack();
        foreach (var host in new[] { api, worker })
        {
            var (_, health) = await host.HealthOnce(Waiting("healthy"), TimeSpan.FromSeconds(10));
            Assert.That(health, Does.Contain("""{"name":"payments:waiting","status":"healthy","instructions":"0","recalls":"0","clearingBookings":"0"}"""), host.Output);
        }
    }

    private static Func<JsonElement, bool> Waiting(string status) => health => health.GetProperty("checks").EnumerateArray()
        .Any(check => check.GetProperty("name").GetString() == "payments:waiting" && check.GetProperty("status").GetString() == status);

    /// <summary>A database whose account has a feed that is given to the corporate customer harbour-traders.</summary>
    private static async Task<TestDatabase> WithAccount()
    {
        var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, Number, "NZD");
        await Feeds.Give(database, Number, "harbour-traders");
        return database;
    }

    private static StandInAccount Funded(StandIn standIn)
    {
        var account = standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        account.Deposit(1000m);
        return account;
    }

    private static HostProcess StartApi(TestDatabase database, StandIn? standIn, int operatorPort)
    {
        var variables = standIn is null ? Variables.Of(database) : Variables.Of(database).WithFineract(standIn);
        variables["Operator__Url"] = $"http://127.0.0.1:{operatorPort}";
        variables["Operator__Credentials__ana"] = OperatorSecret;
        variables["Payments__Waiting__Limit"] = WaitingLimit;
        return HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
    }

    /// <summary>Lets the client of bank-api in as the corporate customer that has the account, and gives back the secret.</summary>
    private static async Task<string> LetIn(HostProcess api, int operatorPort)
    {
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        return await api.LetIn(listener, "harbour-traders");
    }

    private static HostProcess StartWorker(TestDatabase database, StandIn standIn)
    {
        var variables = Variables.Of(database).WithFineract(standIn);
        variables["Channels__Intake__Interval"] = EverySecond;
        variables["Payments__Completion__Interval"] = EverySecond;
        variables["Payments__Waiting__Limit"] = WaitingLimit;
        return HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Send(HostProcess api)
    {
        const string instruction =
            """
            { "instructionId": "pay-1", "amount": { "amount": "600.00", "currency": "NZD" },
              "payee": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" }, "reference": "Order 88" }
            """;
        return await Ask(api, new HttpRequestMessage(HttpMethod.Post, $"/v1/accounts/{Number}/payment-instructions")
        {
            Content = new StringContent(instruction, Encoding.UTF8, "application/json"),
        });
    }

    /// <summary>The end-to-end ids of the feed's entries, once it gives so many, or after 30 seconds.</summary>
    private static async Task<IReadOnlyList<string?>> EndToEndIds(HostProcess api, int entries)
    {
        for (var n = 0; ; n++)
        {
            var (_, body) = await Ask(api, new HttpRequestMessage(HttpMethod.Get, $"/v1/accounts/{Number}/entries"));
            if ((body.TryGetProperty("entries", out var given) && given.GetArrayLength() >= entries) || n == 150)
            {
                return [.. given.EnumerateArray().Select(entry => entry.TryGetProperty("endToEndId", out var id) ? id.GetString() : null)];
            }

            await Task.Delay(200);
        }
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Ask(HostProcess api, HttpRequestMessage request)
    {
        using (request)
        {
            using var response = await api.Client.SendAsync(request);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return (response.StatusCode, body.RootElement.Clone());
        }
    }
}
