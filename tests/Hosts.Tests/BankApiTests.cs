using System.Net;
using System.Net.Http.Headers;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH7 R21 and CH8 R35 in the host: the stand-in credentials that bank-api no longer has, and the statements it gives with no backend.</summary>
public sealed class BankApiTests
{
    private const string Variable = "Channels__StandInCredentials__local";

    [TestCase(null)]
    [TestCase("abc")]
    [TestCase("local0123456789abcdefghijklmnopqrstuv")]
    public async Task With_no_credential_in_the_store_bank_api_starts_says_nothing_of_it_and_answers_401_whatever_the_stand_in_was(string? standIn)
    {
        await using var database = await TestRun.FreshDatabase();
        var variables = Variables.Of(database);
        if (standIn is not null)
        {
            variables[Variable] = standIn;
        }

        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        process.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", standIn ?? "none");

        using var accounts = await process.Client.GetAsync("/v1/accounts");

        Assert.That(accounts.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(process.Output, Does.Not.Contain("stand-in").IgnoreCase.And.Not.Contain("StandIn"));
    }

    [Test]
    public async Task With_no_backend_bank_api_gives_a_statement_that_bank_worker_has_made()
    {
        const string number = "99-0001-0000002-000";
        const string operatorSecret = "ana0123456789abcdefghijklmnopqrstuvw";
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        standIn.AddAccount(number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3)).Deposit(100m);
        await Feeds.Start(database, number, "NZD");
        await Feeds.Give(database, number, "harbour-traders");
        var ofWorker = Variables.Of(database).WithFineract(standIn);
        ofWorker["Channels__Intake__Interval"] = "00:00:01";
        await using (var worker = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), ofWorker))
        {
            Assert.That(await worker.WaitUntilAlive(), Is.True, worker.Output);
            await Feeds.Once(database, feeds => feeds[0].Limit == 1);
            standIn.BusinessDate = new DateOnly(2026, 12, 7);
            Assert.That(await Feeds.StatementDates(database, count: 1), Is.EqualTo(new[] { "2026-12-06" }), worker.Output);
        }

        var operatorPort = HostProcess.FreeLoopbackPort();
        var ofApi = Variables.Of(database);
        ofApi["Operator__Url"] = $"http://127.0.0.1:{operatorPort}";
        ofApi["Operator__Credentials__ana"] = operatorSecret;
        await using var api = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), ofApi);
        Assert.That(await api.WaitUntilAlive(), Is.True, api.Output);
        using var listener = OperatorListenerTests.Client(operatorPort, operatorSecret);
        await api.LetIn(listener, "harbour-traders");

        using var response = await api.Client.GetAsync($"/v1/accounts/{number}/statements/2026-12-06");

        var text = await response.Content.ReadAsStringAsync();
        Assert.That((response.StatusCode, response.Content.Headers.ContentType?.MediaType), Is.EqualTo((HttpStatusCode.OK, "application/xml")), text);
        Assert.That(text, Does.Contain("<Amt Ccy=\"NZD\">100.00</Amt>").And.Contain(number));
    }
}
