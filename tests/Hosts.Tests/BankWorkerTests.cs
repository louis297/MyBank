using System.Net;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using MyBank.Hosts.Tests.Support;
using MyBank.Testing;

namespace MyBank.Hosts.Tests;

/// <summary>
/// CH2 R48 to R50, CH4 R24, R47 and R48, CH5 R33 and R34: bank-worker composes the work of Channels, completion and
/// clearing, and runs none of them without a backend.
/// </summary>
public sealed class BankWorkerTests
{
    [TestCase("Channels__Intake__Interval", "soon")]
    [TestCase("Channels__Intake__BusinessDateJumpLimit", "0")]
    [TestCase("Payments__Completion__Interval", "soon")]
    [TestCase("Payments__Clearing__Interval", "soon")]
    [TestCase("Payments__Clearing__Interval", "00:00:00")]
    [TestCase("Payments__Clearing__Interval", "01:00:01")]
    public async Task With_a_setting_it_cannot_read_bank_worker_exits_with_2_and_names_the_variable(string variable, string text)
    {
        var variables = new Dictionary<string, string>
        {
            ["ConnectionStrings__Core"] = Nowhere("mybank_core"),
            ["ConnectionStrings__Channels"] = Nowhere("mybank_channels"),
            ["ConnectionStrings__Payments"] = Nowhere("mybank_payments"),
            ["Bank__TimeZone"] = Variables.TimeZone,
            [variable] = text,
        };
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);

        Assert.That(await process.WaitForExit(), Is.EqualTo(2), process.Output);
        Assert.That(process.Output, Does.Contain(variable));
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
            ["Bank__TimeZone"] = Variables.TimeZone,
        };
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        using var health = await process.HealthOnceItAnswers(HttpStatusCode.OK);

        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK), process.Output);
        using var body = JsonDocument.Parse(await health.Content.ReadAsStringAsync());
        var feeds = body.RootElement.GetProperty("checks").EnumerateArray().Single(check => check.GetProperty("name").GetString() == "channels:feeds");
        Assert.That(feeds.GetProperty("status").GetString(), Is.EqualTo("healthy"));
        var warnings = process.Output.Split('\n').Where(line => line.Contains("warn:", StringComparison.Ordinal)).ToList();
        Assert.That(warnings, Has.Exactly(1).Contains("no backend"), process.Output);
        Assert.That(warnings, Has.Exactly(1).Contains("completed"), "the one entry says that no payment instruction is completed");
        Assert.That(warnings, Has.Exactly(1).Contains("settlement window"), "and that no settlement window is carried out (CH5 R34)");
    }

    [Test]
    public async Task Bank_worker_brings_an_instruction_with_no_answer_to_its_answer()
    {
        const string number = "99-0001-0000002-000";
        const string id = "5f7a0c1d2e3b4a5968778695a4b3c2d1";
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        var account = standIn.AddAccount(number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3));
        account.Deposit(1000m);
        await Payments.Received(database, id, number);
        var variables = Variables.Of(database).WithFineract(standIn);
        variables["Payments__Completion__Interval"] = "00:00:01";
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        Assert.That(await Payments.StateOnceAnswered(database, id), Is.EqualTo("accepted by completion"), process.Output);

        Assert.That(account.Transactions.Where(tx => tx.ExternalId == "MB-" + id).Select(tx => tx.Amount), Is.EqualTo(new[] { 600m }));
        Assert.That(process.Output, Does.Not.Contain("Harbour"));
    }

    /// <summary>CH8 R35: a tick asks the backend for its business date, and the dates before it get their statement days.</summary>
    [Test]
    public async Task Bank_worker_with_a_backend_writes_the_statement_days_of_the_dates_that_ended()
    {
        const string number = "99-0001-0000002-000";
        await using var database = await TestRun.FreshDatabase();
        await using var standIn = await Variables.StartStandIn();
        standIn.AddAccount(number, standIn.AddProduct("CNZD", "NZD", 2, controlAccountId: 3)).Deposit(100m);
        await Feeds.Start(database, number, "NZD");
        var variables = Variables.Of(database).WithFineract(standIn);
        variables["Channels__Intake__Interval"] = "00:00:01";
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        await Feeds.Once(database, feeds => feeds[0].Limit == 1);
        Assert.That(await Feeds.StatementDates(database, count: 0), Is.Empty, "the date of the entry has not ended");

        standIn.BusinessDate = new DateOnly(2026, 12, 8);

        Assert.That(await Feeds.StatementDates(database, count: 2), Is.EqualTo(new[] { "2026-12-06", "2026-12-07" }), process.Output);
    }

    [Test]
    public async Task Bank_worker_with_no_backend_starts_and_writes_no_statement_day()
    {
        await using var database = await TestRun.FreshDatabase();
        await Feeds.Start(database, "99-0001-0000002-000", "NZD");
        var variables = Variables.Of(database);
        variables["Channels__Intake__Interval"] = "00:00:01";
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), variables);
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);
        await Task.Delay(TimeSpan.FromSeconds(2));

        Assert.That(await Feeds.StatementDates(database, count: 0), Is.Empty);
    }

    [Test]
    public async Task Bank_worker_serves_no_statement_route()
    {
        await using var database = await TestRun.FreshDatabase();
        await using var process = HostProcess.Start("bank-worker", HostProcess.FreeLoopbackPort(), Variables.Of(database));
        Assert.That(await process.WaitUntilAlive(), Is.True, process.Output);

        using var response = await process.Client.GetAsync("/v1/accounts/99-0001-0000002-000/statements/2026-12-06");

        Assert.That((response.StatusCode, await response.Content.ReadAsStringAsync()), Is.EqualTo((HttpStatusCode.NotFound, "")));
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
