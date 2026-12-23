using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Health;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.ServedFeed;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH10 R32 to R34: the ticks of intake while the backend's business date jumps, in a small host of the test's, each on a fresh
/// database. "The feed" has a credit of 1.00, booked on 2026-12-05.
/// </summary>
public class HeldBusinessDateTests
{
    private static readonly BusinessDate NewYear = BusinessDate.Of(2027, 1, 1);

    [Test]
    public async Task During_a_jump_entries_are_served_and_no_date_ends_until_an_operator_confirms_it()
    {
        await using var database = await TestRun.FreshDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend { BusinessDate = December(8) };
        var canned = backend.Account(account).Credit("1", 1m, booked: December(5));
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00");
        using var meters = new FeedMeters(host.Services.GetRequiredService<IMeterFactory>());
        await host.WaitForTicks(1);
        Assert.That(await AcceptedDates(database.Channels), Is.EqualTo(new[] { "2026-12-08 09:30" }));
        Assert.That(await Days(), Is.EqualTo(new[] { "2026-12-05", "2026-12-06", "2026-12-07" }));
        Assert.That(await Health(host), Is.EqualTo((HealthStatus.Healthy, (object?)null)));

        backend.BusinessDate = NewYear;
        canned.Credit("2", 1m, booked: December(8));
        await Tick(host, 2);
        await Tick(host, 3);

        Assert.That(await AcceptedDates(database.Channels), Has.Count.EqualTo(1));
        Assert.That(await BusinessDateJumps(database.Channels), Is.EqualTo(new[] { "2026-12-08 to 2027-01-01, seen 09:31, open" }));
        Assert.That(await Days(), Has.Count.EqualTo(3));
        var feed = await FeedById(database.Channels, feedId);
        Assert.That((feed.ServingLimit, feed.StopReason, feed.NextStatementDate), Is.EqualTo((2L, (string?)null, (BusinessDate?)December(8))));
        Assert.That((await Checks(database.Channels, feedId)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { December(8), null, null }));
        Assert.That(host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Warning).Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Warning }));
        Assert.That(meters.Jumps, Is.EqualTo(1));
        Assert.That(await Health(host), Is.EqualTo((HealthStatus.Degraded, (object?)"2027-01-01")));

        Assert.That(
            await new BusinessDateConfirming(Contexts(database.Channels), host.Time, NullLogger<BusinessDateConfirming>.Instance).Confirm("2027-01-01", "local", CancellationToken.None),
            Is.EqualTo(new ConfirmBusinessDateOutcome.Confirmed()));
        Assert.That(await Health(host), Is.EqualTo((HealthStatus.Healthy, (object?)null)));
        await Tick(host, 4);

        var days = await Days();
        Assert.That((days[3], days[^1], days.Count), Is.EqualTo(("2026-12-08", "2026-12-31", 27)));
        Assert.That((await FeedById(database.Channels, feedId)).NextStatementDate, Is.EqualTo(NewYear));
        await Invariants.Hold(database.Channels, feedId);

        async Task<IReadOnlyList<string>> Days() => [.. (await StatementDays(database.Channels, feedId)).Select(day => day.StatementDate.ToString())];
    }

    [Test]
    public async Task A_tick_that_gets_no_date_ends_no_jump_and_one_that_is_back_within_the_limit_does()
    {
        await using var database = await TestRun.FreshDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend { BusinessDate = December(8) };
        backend.Account(account).Credit("1", 1m, booked: December(8));
        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:01:00");
        await host.WaitForTicks(1);
        backend.BusinessDate = NewYear;
        await Tick(host, 2);

        backend.BusinessDateUnreachable = "away";
        await Tick(host, 3);
        Assert.That(await BusinessDateJumps(database.Channels), Is.EqualTo(new[] { "2026-12-08 to 2027-01-01, seen 09:31, open" }));

        backend.BusinessDateUnreachable = null;
        backend.BusinessDate = December(9);
        await Tick(host, 4);
        Assert.That(await BusinessDateJumps(database.Channels), Is.EqualTo(new[] { "2026-12-08 to 2027-01-01, seen 09:31, ended 09:33" }));
        Assert.That(await AcceptedDates(database.Channels), Is.EqualTo(new[] { "2026-12-08 09:30", "2026-12-09 09:33" }));
        Assert.That((await StatementDays(database.Channels, feedId)).Select(day => day.StatementDate), Is.EqualTo(new[] { December(8) }));
    }

    [Test]
    public async Task On_a_store_with_statement_days_and_no_accepted_date_the_first_date_is_taken_however_far_it_is()
    {
        await using var database = await TestRun.FreshDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend { BusinessDate = December(20) };
        backend.Account(account).Credit("1", 1m, booked: December(5));
        await IntakeRunTests.Run(database.Channels, backend, feedId, businessDate: December(6));
        Assert.That((await StatementDays(database.Channels, feedId)).Select(day => day.StatementDate), Is.EqualTo(new[] { December(5) }));

        await using var host = await WorkerHost.Start(database.Channels, backend);
        await host.WaitForTicks(1);

        Assert.That(await AcceptedDates(database.Channels), Is.EqualTo(new[] { "2026-12-20 09:30" }));
        Assert.That((await StatementDays(database.Channels, feedId))[^1].StatementDate, Is.EqualTo(December(19)));
    }

    /// <summary>Lets the time go on by one interval, and waits until the tick with the number has ended.</summary>
    private static async Task Tick(WorkerHost host, int number)
    {
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.WaitForTicks(number);
    }

    /// <summary>The status of the check channels:feeds, and the business date that it says the bank is held at.</summary>
    private static async Task<(HealthStatus Status, object? Held)> Health(WorkerHost host)
    {
        var check = (await host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync()).Entries[FeedsHealthCheck.Name];
        return (check.Status, check.Data.GetValueOrDefault(FeedsHealthCheck.HeldBusinessDateField));
    }
}
