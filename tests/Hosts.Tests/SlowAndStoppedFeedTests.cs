using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH11 R1, R5 and R16: a feed whose backend does not answer, and a feed that is stopped, end to end with a stand-in as Fineract.</summary>
public sealed class SlowAndStoppedFeedTests
{
    private const string First = "99-0001-0000002-000";
    private const string Second = "99-0001-0000003-000";
    private const string OperatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";

    [Test]
    public async Task While_Fineract_does_not_answer_for_one_account_the_entries_of_another_are_served()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        var product = standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3);
        var (first, second) = (standIn.AddAccount(First, product), standIn.AddAccount(Second, product));
        first.Deposit(100m);
        second.Deposit(200m);
        await Feeds.Start(database, First, "NZD");
        await Feeds.Start(database, Second, "NZD");
        await Feeds.Give(database, First, "harbour-traders");
        await Feeds.Give(database, Second, "kauri-foods");
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using var api = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), OperatorListenerTests.Variables(database, operatorPort));
        await using var worker = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), EverySecond(database, standIn));
        Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, OperatorSecret);
        var ofFirst = await Credentials.Issue(listener, "harbour-traders");
        var ofSecond = await Credentials.Issue(listener, "kauri-foods");
        Assert.That((await EntriesOnce(api, First, ofFirst, 1), await EntriesOnce(api, Second, ofSecond, 1)), Is.EqualTo((1, 1)), worker.Output);

        // The run of the first account goes on from here until the adapter gives its request up.
        standIn.GiveNoResponseFor(first);
        Assert.That(await LineOnce(worker, "warn:", First, "passed over"), Is.Not.Null, worker.Output);
        first.Deposit(1m);
        second.Deposit(2m);

        Assert.That(await EntriesOnce(api, Second, ofSecond, 2), Is.EqualTo(2), worker.Output);
        Assert.That(await Entries(api, First, ofFirst), Is.EqualTo(1));

        standIn.ComeBack();
        Assert.That(await EntriesOnce(api, First, ofFirst, 2), Is.EqualTo(2), worker.Output);
    }

    [Test]
    public async Task A_worker_that_starts_beside_a_stopped_feed_tells_of_it_once()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(First, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        account.Deposit(100m);
        account.ShiftBalance(1m);
        await Feeds.Start(database, First, "NZD");
        await using (var before = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), EverySecond(database, standIn)))
        {
            Assert.That(await before.WaitUntilAlive(), Is.True, before.Output);
            Assert.That((await Feeds.Once(database, feeds => feeds[0].Stopped))[0].Stopped, Is.True, before.Output);
            before.Terminate();
            Assert.That(await before.WaitForExit(), Is.Zero, before.Output);
        }

        await using var worker = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), EverySecond(database, standIn));
        Assert.That(await worker.WaitUntilAlive(), Is.True, worker.Output);

        // The warning is of the second run: the error is told by then, and is not told again.
        Assert.That(await LineOnce(worker, "warn:", First, "still stopped"), Is.Not.Null, worker.Output);
        var errors = worker.Output.Split('\n').Where(line => line.Contains("fail:", StringComparison.Ordinal) && line.Contains(First, StringComparison.Ordinal)).ToList();
        Assert.That(errors, Has.One.Items.And.One.Contains("balanceDiffers"), worker.Output);
    }

    private static Dictionary<string, string> EverySecond(TestDatabase database, FineractStandIn.StandIn standIn)
    {
        var variables = Variables.Of(database).WithFineract(standIn);
        variables["Channels__Intake__Interval"] = "00:00:01";
        return variables;
    }

    /// <summary>How many entries of an account bank-api serves.</summary>
    private static async Task<int> Entries(HostProcess api, string account, string secret)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/accounts/{account}/entries");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        using var response = await api.Client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), text);
        using var page = JsonDocument.Parse(text);
        return page.RootElement.GetProperty("entries").GetArrayLength();
    }

    /// <summary>The same, once there are so many, or after 60 seconds.</summary>
    private static async Task<int> EntriesOnce(HostProcess api, string account, string secret, int count)
    {
        for (var n = 0; ; n++)
        {
            var entries = await Entries(api, account, secret);
            if (entries >= count || n == 300)
            {
                return entries;
            }

            await Task.Delay(200);
        }
    }

    /// <summary>The first line of a host's log that holds each of these, once there is one, or null after 60 seconds.</summary>
    private static async Task<string?> LineOnce(HostProcess host, params string[] words)
    {
        for (var n = 0; ; n++)
        {
            var line = host.Output.Split('\n').FirstOrDefault(line => words.All(word => line.Contains(word, StringComparison.Ordinal)));
            if (line is not null || n == 300)
            {
                return line;
            }

            await Task.Delay(200);
        }
    }
}
