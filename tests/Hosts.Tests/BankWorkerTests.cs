using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>CH2 R48 to R50: bank-worker composes the work of Channels, and runs no intake without a backend.</summary>
public sealed class BankWorkerTests
{
    [Test]
    public async Task With_an_interval_it_cannot_read_bank_worker_exits_with_2_and_names_the_variable()
    {
        var variables = new Dictionary<string, string>
        {
            ["ConnectionStrings__Core"] = Nowhere("mybank_core"),
            ["ConnectionStrings__Channels"] = Nowhere("mybank_channels"),
            ["ConnectionStrings__Payments"] = Nowhere("mybank_payments"),
            ["Channels__Intake__Interval"] = "soon",
        };
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.Output, Does.Contain("Channels__Intake__Interval"));
        Assert.That(process.Output, Does.Not.Contain("nowhere.invalid"));
        Assert.That(process.EverAnswered, Is.False);
    }

    [Test]
    public async Task Bank_worker_starts_says_it_has_no_backend_and_its_health_has_channels_feeds()
    {
        await using var database = await TestRun.FreshDatabase();
        var variables = new Dictionary<string, string>
        {
            ["ConnectionStrings__Core"] = database.Core,
            ["ConnectionStrings__Channels"] = database.Channels,
            ["ConnectionStrings__Payments"] = database.Payments,
        };
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        using var health = await process.HealthOnceItAnswers(HttpStatusCode.OK);

        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK), process.Output);
        using var body = JsonDocument.Parse(await health.Content.ReadAsStringAsync());
        var fourth = body.RootElement.GetProperty("checks")[3];
        Assert.That((fourth.GetProperty("name").GetString(), fourth.GetProperty("status").GetString()), Is.EqualTo(("channels:feeds", "healthy")));
        var warnings = process.Output.Split('\n').Where(line => line.Contains("warn:", StringComparison.Ordinal)).ToList();
        Assert.That(warnings, Has.Exactly(1).Contains("no backend"), process.Output);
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
