using System.Net;
using System.Net.Http.Headers;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH7 R21 in the host: bank-api and the stand-in credentials that it no longer has.</summary>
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
}
