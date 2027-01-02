using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MyBank.FineractStandIn;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CO2 R22 and R32: the table "A host and its store", for each host over a store that the test fills.</summary>
[TestFixture("bank-api")]
[TestFixture("bank-worker")]
public sealed class BetweenBackendsTests(string host)
{
    private const string Number = "99-0001-0000002-000";
    private const string PaymentId = "5f7a0c1d2e3b4a5968778695a4b3c2d1";
    private const string OperatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";
    private const string EverySecond = "00:00:01";

    /// <summary>How long a check may take to say what the store holds: it reads the store each time it is asked.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>The setting was changed, and nothing was carried over.</summary>
    [Test]
    public async Task A_host_on_the_new_core_over_a_store_in_fineract_starts_and_says_so_until_the_feeds_are_in_its_backend()
    {
        await using var database = await WithAFeedIn("fineract");
        await using var process = Start(database, variables => variables.WithTheNewCore(("NZD", "1010-NZD")));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        var (status, body) = await process.HealthOnce(FeedsCheck("degraded", "1"), Limit);

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK), body);
        Assert.That(body, Does.Contain("""{"name":"channels:feeds","status":"degraded","feeds":"1","stopped":"0","unchecked":"1","inAnotherBackend":"1"}""").And.Contain("\"backend\":\"newcore\""));
        if (host == "bank-worker")
        {
            Assert.That(process.Output.Split('\n'), Has.Exactly(1).Contains("newcore").And.Contains("fineract"), process.Output);
        }

        await Feeds.PutIn(database, "newcore");
        (_, body) = await process.HealthOnce(FeedsCheck("healthy", "0"), Limit);
        Assert.That(FeedsCheck("healthy", "0")(JsonDocument.Parse(body).RootElement), Is.True, body);
    }

    /// <summary>A store that went on in the new core is given its old backend, which still has the account and the money.</summary>
    [Test]
    public async Task A_host_on_fineract_over_a_store_in_the_new_core_books_nothing_until_the_feeds_are_in_its_backend()
    {
        await using var database = await WithAFeedIn("newcore");
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(Number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        account.Deposit(1000m);
        if (host == "bank-worker")
        {
            await Payments.Received(database, PaymentId, Number);
        }

        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var process = Start(database, variables => variables.WithFineract(standIn), operatorPort);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        var (_, body) = await process.HealthOnce(FeedsCheck("degraded", "1"), Limit);
        Assert.That(FeedsCheck("degraded", "1")(JsonDocument.Parse(body).RootElement), Is.True, body);
        var secret = host == "bank-api" ? await LetIn(process, operatorPort) : string.Empty;

        if (host == "bank-api")
        {
            Assert.That((await Send(process, secret)).Status, Is.EqualTo(HttpStatusCode.ServiceUnavailable), process.Output);
            Assert.That(await Payments.Ids(database), Is.Empty);
            Assert.That((await Ask(process, secret, new HttpRequestMessage(HttpMethod.Get, $"/v1/accounts/{Number}/entries"))).Status, Is.EqualTo(HttpStatusCode.OK), "the feed is served");
        }
        else
        {
            // Two ticks of completion and of intake: time enough to book, and to take the deposit in.
            await Task.Delay(TimeSpan.FromSeconds(3));
            Assert.That((await Feeds.Once(database, _ => true)).Single().Last, Is.Zero, process.Output);
        }

        Assert.That(account.Transactions.Count(transaction => transaction.ExternalId is not null), Is.Zero, "nothing was booked");

        await Feeds.PutIn(database, "fineract");

        if (host == "bank-api")
        {
            var (status, answer) = await Send(process, secret);
            Assert.That((status, answer.GetProperty("answer").GetString()), Is.EqualTo((HttpStatusCode.OK, "accepted")), process.Output);
        }
        else
        {
            Assert.That(await Payments.StateOnceAnswered(database, PaymentId), Is.EqualTo("accepted by completion"), process.Output);
            Assert.That((await Feeds.Once(database, feeds => feeds[0].Limit >= 2))[0].Limit, Is.EqualTo(2), process.Output);
        }
    }

    [Test]
    public async Task A_host_with_no_backend_leaves_the_field_out()
    {
        await using var database = await WithAFeedIn("fineract");
        await using var process = Start(database, variables => variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        var (_, body) = await process.HealthOnce(_ => true);

        Assert.That(body, Does.Contain("""{"name":"channels:feeds","status":"healthy","feeds":"1","stopped":"0","unchecked":"1"}"""), process.Output);
    }

    private static async Task<TestDatabase> WithAFeedIn(string backend)
    {
        var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, Number, "NZD");
        await Feeds.Give(database, Number, "harbour-traders");
        await Feeds.PutIn(database, backend);
        return database;
    }

    private HostProcess Start(TestDatabase database, Func<Dictionary<string, string>, Dictionary<string, string>> withBackend, int? operatorPort = null)
    {
        var variables = withBackend(Variables.Of(database));
        variables["Channels__BackendWatch__Interval"] = EverySecond;
        if (host == "bank-api")
        {
            variables["Operator__Url"] = $"http://127.0.0.1:{operatorPort ?? HostProcess.FreeLoopbackPort()}";
            variables["Operator__Credentials__ana"] = OperatorSecret;
        }
        else
        {
            variables["Channels__Intake__Interval"] = EverySecond;
            variables["Payments__Completion__Interval"] = EverySecond;
            variables["Payments__Clearing__Interval"] = EverySecond;
        }

        return HostProcess.Start(host, HostProcess.FreeLoopbackPort(), variables);
    }

    private static Func<JsonElement, bool> FeedsCheck(string status, string inAnotherBackend) => health => health.GetProperty("checks").EnumerateArray().Any(
        check => check.GetProperty("name").GetString() == "channels:feeds"
            && check.GetProperty("status").GetString() == status
            && check.TryGetProperty("inAnotherBackend", out var number) && number.GetString() == inAnotherBackend);

    private static async Task<string> LetIn(HostProcess api, int operatorPort)
    {
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        return await Credentials.Issue(listener, "harbour-traders");
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> Send(HostProcess api, string secret) =>
        Ask(api, secret, new HttpRequestMessage(HttpMethod.Post, $"/v1/accounts/{Number}/payment-instructions")
        {
            Content = new StringContent(
                """
                { "instructionId": "pay-1", "amount": { "amount": "600.00", "currency": "NZD" },
                  "payee": { "name": "Harbour Supplies Ltd", "account": "06-0501-0987654-001" }, "reference": "Order 88" }
                """,
                Encoding.UTF8,
                "application/json"),
        });

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Ask(HostProcess api, string secret, HttpRequestMessage request)
    {
        using (request)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            using var response = await api.Client.SendAsync(request);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return (response.StatusCode, body.RootElement.Clone());
        }
    }
}
