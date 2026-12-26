using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Tests.Support;
using MyBank.Core.Ledger;

namespace MyBank.Core.Accounts.Tests;

/// <summary>CL6 R14 and R15: the health check core:books, made as a host makes it, and that books which differ hold nothing up.</summary>
public sealed class BooksHealthCheckTests : ProofFixture
{
    [Test]
    public async Task Books_that_nobody_has_proved_are_healthy_and_say_so()
    {
        await ACore();

        Assert.That(await Check(), Is.EqualTo("Healthy books=notProved"));
    }

    [Test]
    public async Task It_says_what_the_last_proof_run_found()
    {
        await ACore();
        var account = await AccountWith(300m);

        var agree = await Recorded(Prove());
        Assert.That(await Check(), Is.EqualTo($"Healthy books=agree proofRunId={agree.Id} runDate=2027-03-01 unbalancedCurrencies=0 differingGlAccounts=0 differingAccounts=0"));

        await WriteBalance(account, "KeptBalance = 300.01");
        Assert.That(await Check(), Does.StartWith("Healthy books=agree"), "nobody has proved the books since");
        var differ = await Recorded(Prove());
        Assert.That(await Check(), Is.EqualTo($"Degraded books=differ proofRunId={differ.Id} runDate=2027-03-01 unbalancedCurrencies=0 differingGlAccounts=1 differingAccounts=1"));

        await WriteBalance(account, "KeptBalance = 300");
        Assert.That(await Check(), Does.StartWith("Degraded books=differ"), "until a later proof run says that they agree");
        await Recorded(Prove());
        Assert.That(await Check(), Does.StartWith("Healthy books=agree"));
    }

    /// <summary>PE5 R8.</summary>
    [Test]
    public async Task An_account_that_differs_by_the_date_since_which_it_is_unused_alone_degrades_it()
    {
        await ACore();
        var account = await AccountWith(300m);
        await WriteBalance(account, "UnusedSince = '2027-03-02'");

        var differ = await Recorded(Prove());

        Assert.That(differ.Found, Is.EqualTo(ProofFindings.Of(0, 0, 1)));
        Assert.That(await Check(), Is.EqualTo($"Degraded books=differ proofRunId={differ.Id} runDate=2027-03-01 unbalancedCurrencies=0 differingGlAccounts=0 differingAccounts=1"));
        await WriteBalance(account, "UnusedSince = '2027-03-01'");
    }

    /// <summary>The server takes the connection and says nothing, so the check ends by its own limit.</summary>
    [Test]
    public async Task A_store_that_does_not_answer_is_unhealthy()
    {
        using var silent = new TcpListener(IPAddress.Loopback, 0);
        silent.Start();
        var port = ((IPEndPoint)silent.LocalEndpoint).Port;

        Assert.That(await Check($"Server=127.0.0.1,{port};Database=x;User ID=x;Password=x;Connect Timeout=30"), Is.EqualTo("Unhealthy"));
    }

    [Test]
    public async Task Books_that_differ_hold_nothing_up()
    {
        await ACore();
        var (wrong, other) = (await AccountWith(300m), await AccountWith(100m));
        await WriteBalance(wrong, "KeptBalance = 300.01");
        Assert.That((await Recorded(Prove())).Found.Books, Is.EqualTo(ProvedBooks.Differ));

        await Posted(Credit(other, NzdOf(50m), Cash1));
        await Placed(PlaceHold(other, NzdOf(20m)));
        await OnDay(2);
        await Posted(Credit(other, NzdOf(1m), Cash1));
    }

    private async Task<string> Check(string? core = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Core"] = core ?? Database.Core,
            ["Bank:TimeZone"] = "Pacific/Auckland",
        }).Build();
        await using var services = new ServiceCollection()
            .AddLogging(logging => logging.ClearProviders())
            .AddSingleton<TimeProvider>(Clock)
            .AddLedger(configuration)
            .AddAccounts(configuration)
            .AddBooksHealthCheck()
            .BuildServiceProvider();

        var report = await services.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        Assert.That(report.Entries.Keys, Is.EqualTo(new[] { "core:business-date", "core:books" }));
        var entry = report.Entries["core:books"];
        return string.Join(' ', entry.Data.Select(field => $"{field.Key}={field.Value}").Prepend(entry.Status.ToString()));
    }
}
