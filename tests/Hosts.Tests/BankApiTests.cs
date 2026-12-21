using System.Net;
using Microsoft.Data.SqlClient;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH1 R20 in the host: bank-api and its stand-in credentials.</summary>
public sealed class BankApiTests
{
    private const string Variable = "Channels__StandInCredentials__local";

    [Test]
    public async Task With_a_secret_of_31_characters_bank_api_exits_with_2_names_the_variable_and_holds_no_secret()
    {
        var secret = new string('s', 31);
        var variables = new Dictionary<string, string>
        {
            ["ConnectionStrings__Core"] = Nowhere("mybank_core"),
            ["ConnectionStrings__Channels"] = Nowhere("mybank_channels"),
            ["ConnectionStrings__Payments"] = Nowhere("mybank_payments"),
            [Variable] = secret,
        };
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.Output, Does.Contain(Variable));
        Assert.That(process.Output, Does.Contain("did not start"));
        Assert.That(process.Output, Does.Not.Contain(secret).And.Not.Contain("nowhere.invalid"));
        Assert.That(process.EverAnswered, Is.False);
    }

    [Test]
    public async Task With_no_stand_in_credential_bank_api_starts_warns_and_answers_401()
    {
        var database = await TestRun.SharedDatabase();
        var variables = new Dictionary<string, string>
        {
            ["ConnectionStrings__Core"] = database.Core,
            ["ConnectionStrings__Channels"] = database.Channels,
            ["ConnectionStrings__Payments"] = database.Payments,
        };
        await using var process = HostProcess.Start("bank-api", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        using var accounts = await process.Client.GetAsync("/v1/accounts");

        Assert.That(accounts.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var warnings = process.Output.Split('\n').Where(line => line.Contains("warn:", StringComparison.Ordinal)).ToList();
        Assert.That(warnings, Has.Exactly(1).Contains("stand-in credential"), process.Output);
    }

    private static string Nowhere(string login) => new SqlConnectionStringBuilder
    {
        DataSource = "nowhere.invalid",
        InitialCatalog = "MyBank",
        UserID = login,
        Password = "NotARealPassword1",
        ConnectTimeout = 3,
        TrustServerCertificate = true,
    }.ConnectionString;
}
