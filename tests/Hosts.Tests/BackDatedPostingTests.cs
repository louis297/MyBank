using System.Text.Json;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;
using static MyBank.Hosts.Tests.Support.NewCoreHosts;

namespace MyBank.Hosts.Tests;

/// <summary>CL4 R15: bank-api posts into the past of the new core and reads what an account held on a day, and both hosts keep it.</summary>
public sealed class BackDatedPostingTests
{
    private const string Aroha = "99-0001-0500007-000";
    private const string BusinessDate = "/operator/core/business-date";

    /// <summary>One credit before three closes and a back-dated one after them, and then both hosts stop and start.</summary>
    [Test]
    public async Task What_an_account_held_on_a_day_is_read_as_the_books_stand_and_as_they_stood_at_a_close()
    {
        await using var database = await TestRun.FreshDatabase();
        var operatorPort = HostProcess.FreeLoopbackPort();
        await using (var api = StartApi(database, operatorPort))
        await using (var worker = StartWorker(database))
        {
            Assert.That(await Task.WhenAll(api.WaitUntilAlive(), worker.WaitUntilAlive()), Has.All.True, api.Output + worker.Output);
            using var listener = Listener(operatorPort);
            await OpenTheFirst(listener);
            await Ask(
                listener,
                "/operator/core/gl-accounts",
                """{ "glAccountNumber": "1010-NZD", "name": "Settlement (NZD)", "glAccountType": "asset", "currency": "NZD", "hasSubledger": false }""");
            Assert.That(Dates(await Credit(listener, "OP-credit-1", "500.00")), Is.EqualTo(("posted", "2027-03-01", "2027-03-01")));
            foreach (var day in new[] { 1, 2, 3 })
            {
                await Ask(listener, "/operator/core/closed-business-dates", $$"""{ "businessDate": "2027-03-0{{day}}" }""");
                var opened = await Once(listener, BusinessDate, body => Text(body, "businessDate") == $"2027-03-0{day + 1}");
                Assert.That(Text(opened, "businessDate"), Is.EqualTo($"2027-03-0{day + 1}"), worker.Output);
            }

            Assert.That(Dates(await Credit(listener, "OP-credit-2", "50.00", "2027-03-02")), Is.EqualTo(("posted", "2027-03-04", "2027-03-02")));
            await IsAsItWasPosted(listener);

            Assert.That(
                await Credit(listener, "OP-credit-3", "1.00", "2027-03-05"),
                Is.EqualTo("""{"outcome":"refused","reasonKind":"bookkeeping","reason":"valueDateAfterBusinessDate","businessDate":"2027-03-04"}"""));
            Assert.That(
                await Credit(listener, "OP-credit-3", "1.00", "2027-02-28"),
                Is.EqualTo($$"""{"outcome":"refused","reasonKind":"business","reason":"valueDateBeforeOpening","accountNumber":"{{Aroha}}","openedDate":"2027-03-01"}"""));
            await IsAsItWasPosted(listener);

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
        await IsAsItWasPosted(again);
        Assert.That(await BusinessDateHistory.Problems(database), Is.Empty);
        Assert.That(await EodRuns.Problems(database), Is.Empty);
        Assert.That(await InterestBooks.Problems(database), Is.Empty);
        Assert.That(await LedgerBooks.Problems(database), Is.Empty);
        Assert.That(await SubledgerBooks.Problems(database), Is.Empty);
    }

    /// <summary>Holds every balance and line that the two credits left.</summary>
    private static async Task IsAsItWasPosted(HttpClient listener)
    {
        Assert.That(await Balance(listener, $"{Accounts}/{Aroha}"), Is.EqualTo("550.00"));
        Assert.That(await On(string.Empty, 1, 2, 3, 4), Is.EqualTo(new[] { "500.00", "550.00", "550.00", "550.00" }), "as the books stand");
        Assert.That(await On("/closed-business-dates/2027-03-03", 1, 2, 3), Is.All.EqualTo("500.00"), "as they stood at the close of 2027-03-03");
        Assert.That(await Balance(listener, "/operator/core/gl-accounts/2010-NZD/balances/2027-03-03"), Is.EqualTo("500.00"), "a GL account is read by booking date");
        Assert.That(await Balance(listener, "/operator/core/gl-accounts/2010-NZD"), Is.EqualTo("550.00"));
        using var document = JsonDocument.Parse(await Read(listener, $"{Accounts}/{Aroha}/lines/0"));
        Assert.That(
            document.RootElement.GetProperty("lines").EnumerateArray().Select(line => (Of(line, "side"), Of(line, "bookingDate"), Of(line, "valueDate"))),
            Is.EqualTo(new[] { ("credit", "2027-03-01", "2027-03-01"), ("credit", "2027-03-04", "2027-03-02") }));

        async Task<List<string?>> On(string close, params int[] days)
        {
            var balances = new List<string?>();
            foreach (var day in days)
            {
                balances.Add(await Balance(listener, $"{Accounts}/{Aroha}/balances/2027-03-0{day}{close}"));
            }

            return balances;
        }

        static string? Of(JsonElement line, string field) => line.GetProperty(field).GetString();
    }

    private static Task<string> Credit(HttpClient listener, string reference, string amount, string? valueDate = null)
    {
        var from = valueDate is null ? string.Empty : $", \"valueDate\": \"{valueDate}\"";
        return Ask(
            listener,
            "/operator/core/credits",
            $$$"""{ "postingReference": "{{{reference}}}", "accountNumber": "{{{Aroha}}}", "amount": { "amount": "{{{amount}}}", "currency": "NZD" }, "glAccountNumber": "1010-NZD"{{{from}}} }""");
    }

    private static (string?, string?, string?) Dates(string answer) => (Text(answer, "outcome"), Text(answer, "bookingDate"), Text(answer, "valueDate"));

    private static async Task<string?> Balance(HttpClient listener, string path)
    {
        using var document = JsonDocument.Parse(await Read(listener, path));
        return document.RootElement.GetProperty("balance").GetProperty("amount").GetString();
    }
}
