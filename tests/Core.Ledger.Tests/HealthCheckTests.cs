using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.Tests.Support;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests;

/// <summary>CL1 R24: the health check core:business-date, made as a host makes it.</summary>
public sealed class HealthCheckTests : LedgerFixture
{
    private static readonly DateTimeOffset DueAt = new(2027, 3, 1, 11, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task A_core_that_was_never_started_is_healthy_and_says_none()
    {
        await Empty();

        Assert.That(await Check(), Is.EqualTo("Healthy state=none"));
    }

    [Test]
    public async Task In_fast_forward_it_says_the_date_and_the_mode_and_nothing_of_the_calendar()
    {
        await InFastForward();
        Assert.That(await Check(), Is.EqualTo("Healthy state=open businessDate=2027-03-01 calendarMode=fastForward"));

        await Closing().Start(First, CancellationToken.None);
        Assert.That(await Check(), Is.EqualTo("Degraded state=closing businessDate=2027-03-01 calendarMode=fastForward"));
    }

    [Test]
    public async Task On_the_real_calendar_it_is_degraded_from_the_instant_the_date_is_due()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt.AddSeconds(-1));
        Assert.That(await Check(), Is.EqualTo("Healthy state=open businessDate=2027-03-01 calendarMode=realCalendar due=false daysBehind=0"));

        Clock.SetUtcNow(DueAt);
        Assert.That(await Check(), Is.EqualTo("Degraded state=open businessDate=2027-03-01 calendarMode=realCalendar due=true daysBehind=1"));

        Clock.SetUtcNow(DueAt.AddDays(2));
        Assert.That(await Check(), Is.EqualTo("Degraded state=open businessDate=2027-03-01 calendarMode=realCalendar due=true daysBehind=3"));
    }

    /// <summary>The start time of the configuration is the one that decides.</summary>
    [Test]
    public async Task With_a_later_start_time_the_date_is_one_day_behind_and_not_due_until_then()
    {
        await OnTheRealCalendar();
        Clock.SetUtcNow(DueAt.AddHours(1));

        Assert.That(await Check(startTime: "02:30"), Is.EqualTo("Healthy state=open businessDate=2027-03-01 calendarMode=realCalendar due=false daysBehind=1"));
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

    private async Task<string> Check(string? core = null, string? startTime = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Core"] = core ?? Database.Core,
            ["Bank:TimeZone"] = "Pacific/Auckland",
            ["Core:Eod:StartTime"] = startTime,
        }).Build();
        await using var services = new ServiceCollection().AddLogging(logging => logging.ClearProviders()).AddSingleton<TimeProvider>(Clock).AddLedger(configuration).BuildServiceProvider();

        var report = await services.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        var (name, entry) = report.Entries.Single();
        Assert.That(name, Is.EqualTo("core:business-date"));
        return string.Join(' ', entry.Data.Select(field => $"{field.Key}={field.Value}").Prepend(entry.Status.ToString()));
    }
}
