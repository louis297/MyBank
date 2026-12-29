using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using MyBank.Core.Accounts;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Tests.Support;
using MyBank.Core.Interest;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Products;

namespace MyBank.Core.Eod.Tests;

/// <summary>PE3 R25: the health check core:eod, made as a host makes it, with the step list that the hosts compose.</summary>
public sealed class HealthCheckTests : EodFixture
{
    private static readonly StepName ProveBooks = StepName.Of("proveBooks");

    [Test]
    public async Task A_core_that_was_never_started_has_no_run()
    {
        await Empty();

        Assert.That(await Check(), Is.EqualTo("Healthy run=none"));
    }

    [Test]
    public async Task While_the_date_is_open_none_is_under_way()
    {
        await InFastForward();

        Assert.That(await Check(), Is.EqualTo("Healthy run=notUnderWay"));
    }

    [Test]
    public async Task A_date_that_is_due_and_not_yet_closing_is_not_its_to_report()
    {
        await OnTheRealCalendar();
        Clock.Advance(TimeSpan.FromDays(2));

        Assert.That(await Check(), Is.EqualTo("Healthy run=notUnderWay"));
    }

    [Test]
    public async Task While_the_date_is_closing_it_says_since_when_and_at_which_step_the_run_stands()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);
        Clock.Advance(TimeSpan.FromHours(3));
        const string UnderWay = "Degraded run=underWay businessDate=2027-03-01 closingSinceDateTime=2027-03-01T02:00:00Z";
        Assert.That(await Check(), Is.EqualTo($"{UnderWay} step=payInterest stepBegun=false"));

        await EndTheStepsBeforeTheProof(First);
        Assert.That(await Check(), Is.EqualTo($"{UnderWay} step=proveBooks stepBegun=false"));

        await RunRecord().Begin(First, ProveBooks, CancellationToken.None);
        Assert.That(await Check(), Is.EqualTo($"{UnderWay} step=proveBooks stepBegun=true"));

        await Proving().Prove(ProofStep.RequestFor(First), AskedBy.Of("eod"), CancellationToken.None);
        await RunRecord().End(First, ProveBooks, StepCount.Of(0), CancellationToken.None);
        Assert.That(await Check(), Is.EqualTo(UnderWay), "only the finish is left");

        await Closing().Finish(First, CancellationToken.None);
        Assert.That(await Check(), Is.EqualTo("Healthy run=notUnderWay"));
    }

    /// <summary>A step that another build began is what holds up the date, whatever is left of the list of this one.</summary>
    [Test]
    public async Task A_step_that_began_and_is_not_in_the_list_is_where_the_run_stands()
    {
        await InFastForward();
        await Closing().Start(First, CancellationToken.None);
        var gone = StepName.Of("gone");
        await RunRecord().Begin(First, gone, CancellationToken.None);
        const string UnderWay = "Degraded run=underWay businessDate=2027-03-01 closingSinceDateTime=2027-03-01T02:00:00Z";

        Assert.That(await Check(), Is.EqualTo($"{UnderWay} step=gone stepBegun=true"));

        await EndTheStepsBeforeTheProof(First);
        Assert.That(await Check(), Is.EqualTo($"{UnderWay} step=gone stepBegun=true"));

        await RunRecord().End(First, gone, StepCount.Of(0), CancellationToken.None);
        Assert.That(await Check(), Is.EqualTo($"{UnderWay} step=proveBooks stepBegun=false"));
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

    private async Task<string> Check(string? core = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Core"] = core ?? Database.Core, ["Bank:TimeZone"] = "Pacific/Auckland" })
            .Build();
        await using var services = new ServiceCollection()
            .AddLogging(logging => logging.ClearProviders())
            .AddMetrics()
            .AddSingleton<TimeProvider>(Clock)
            .AddLedger(configuration)
            .AddProducts(configuration)
            .AddAccounts(configuration)
            .AddBooksProving()
            .AddInterest(configuration)
            .AddEod(configuration)
            .AddBooksHealthCheck()
            .AddEodHealthCheck()
            .BuildServiceProvider();

        var report = await services.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        Assert.That(report.Entries.Keys, Is.EqualTo(new[] { "core:business-date", "core:books", "core:eod" }));
        var entry = report.Entries["core:eod"];
        return string.Join(' ', entry.Data.Select(field => $"{field.Key}={field.Value}").Prepend(entry.Status.ToString()));
    }
}
