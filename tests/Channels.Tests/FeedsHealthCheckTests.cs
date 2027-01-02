using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Health;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R47, CH7 R28 and CO2 R20: the health check channels:feeds, each on a fresh database.</summary>
public class FeedsHealthCheckTests
{
    [Test]
    public async Task With_no_feed_and_with_two_feeds_that_are_not_stopped_it_is_healthy()
    {
        await using var database = await TestRun.FreshDatabase();

        Assert.That(await Status(database.Channels), Is.EqualTo(HealthStatus.Healthy));

        await StoreFixture.StartedFeed(database.Channels);
        await StoreFixture.StartedFeed(database.Channels);
        Assert.That(await Status(database.Channels), Is.EqualTo(HealthStatus.Healthy));
    }

    [Test]
    public async Task With_one_of_two_stopped_it_is_degraded_and_healthy_again_when_that_feed_has_started_again()
    {
        await using var database = await TestRun.FreshDatabase();
        var (account, feedId) = await StoreFixture.StartedFeed(database.Channels);
        await StoreFixture.StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Balance = MyBank.Primitives.Money.Of(2m, canned.Currency);
        await IntakeRunTests.Run(database.Channels, backend, feedId);

        Assert.That(await Status(database.Channels), Is.EqualTo(HealthStatus.Degraded));

        canned.Balance = null;
        await IntakeRunTests.Run(database.Channels, backend, feedId);
        Assert.That(await Status(database.Channels), Is.EqualTo(HealthStatus.Healthy));
    }

    [Test]
    public async Task A_withdrawn_feed_is_not_counted_and_the_one_that_replaces_it_is()
    {
        await using var database = await TestRun.FreshDatabase();
        var (account, feedId) = await StoreFixture.StartedFeed(database.Channels, "USD");
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m);
        await IntakeRunTests.Run(database.Channels, backend, feedId);
        Assert.That((await Status(database.Channels), await Fields(database.Channels)), Is.EqualTo((HealthStatus.Degraded, "feeds=1 stopped=1 unchecked=1")));

        await StoreFixture.Withdrawn(database.Channels, account);
        Assert.That((await Status(database.Channels), await Fields(database.Channels)), Is.EqualTo((HealthStatus.Healthy, "feeds=0 stopped=0 unchecked=0")));

        await IntakeRunTests.Run(database.Channels, backend, await StoreFixture.StartedAgain(database.Channels, account));
        Assert.That(
            (await Status(database.Channels), await Fields(database.Channels)),
            Is.EqualTo((HealthStatus.Healthy, "feeds=1 stopped=0 unchecked=0 oldestCheckedDateTime=2026-12-22T09:30:00Z")));
    }

    [Test]
    public async Task With_no_feed_every_number_is_0_and_there_is_no_time()
    {
        await using var database = await TestRun.FreshDatabase();

        Assert.That(await Fields(database.Channels), Is.EqualTo("feeds=0 stopped=0 unchecked=0"));
    }

    [Test]
    public async Task It_gives_how_many_feeds_there_are_and_the_oldest_of_their_last_checks_that_agreed()
    {
        await using var database = await TestRun.FreshDatabase();
        var first = StoreFixture.Now;
        var backend = new CannedBackend();
        await StoreFixture.StartedFeed(database.Channels);
        await Agreed(database.Channels, backend, first.AddHours(1));
        var (account, feedId) = await Agreed(database.Channels, backend, first);

        Assert.That(await Fields(database.Channels), Is.EqualTo("feeds=3 stopped=0 unchecked=1 oldestCheckedDateTime=2026-12-22T09:30:00Z"));
        Assert.That(await Status(database.Channels), Is.EqualTo(HealthStatus.Healthy));

        backend.Account(account).Balance = MyBank.Primitives.Money.Of(2m, MyBank.Primitives.Currency.FromCode("NZD"));
        await IntakeRunTests.Run(database.Channels, backend, feedId, time: new FakeTimeProvider(first.AddHours(2)));

        Assert.That(await Fields(database.Channels), Is.EqualTo("feeds=3 stopped=1 unchecked=1 oldestCheckedDateTime=2026-12-22T09:30:00Z"));
        Assert.That(await Status(database.Channels), Is.EqualTo(HealthStatus.Degraded));
    }

    [Test]
    public async Task A_feed_whose_last_check_that_agreed_is_a_day_old_is_shown_and_changes_no_status()
    {
        await using var database = await TestRun.FreshDatabase();
        await Agreed(database.Channels, new CannedBackend(), StoreFixture.Now.AddDays(-1));

        Assert.That(await Status(database.Channels), Is.EqualTo(HealthStatus.Healthy));
        Assert.That(await Fields(database.Channels), Is.EqualTo("feeds=1 stopped=0 unchecked=0 oldestCheckedDateTime=2026-12-21T09:30:00Z"));
    }

    [Test]
    public async Task In_a_host_with_a_backend_it_gives_how_many_live_feeds_are_in_another_and_is_degraded_while_there_is_one()
    {
        await using var database = await TestRun.FreshDatabase();
        Assert.That(await Fields(database.Channels, "canned"), Is.EqualTo("feeds=0 stopped=0 unchecked=0 inAnotherBackend=0"));
        var (account, first) = await StoreFixture.StartedFeed(database.Channels);
        var (_, second) = await StoreFixture.StartedFeed(database.Channels);
        await StoreFixture.PutIn(database.Channels, first, "another");
        await StoreFixture.PutIn(database.Channels, second, "canned");
        await StoreFixture.StartedFeed(database.Channels);

        Assert.That(
            (await Status(database.Channels, "canned"), await Fields(database.Channels, "canned")),
            Is.EqualTo((HealthStatus.Degraded, "feeds=3 stopped=0 unchecked=3 inAnotherBackend=1")));
        Assert.That((await Status(database.Channels, "another"), await Fields(database.Channels, "another")), Is.EqualTo((HealthStatus.Degraded, "feeds=3 stopped=0 unchecked=3 inAnotherBackend=1")));
        Assert.That(
            (await Status(database.Channels), await Fields(database.Channels)),
            Is.EqualTo((HealthStatus.Healthy, "feeds=3 stopped=0 unchecked=3")), "a host with no backend leaves the field out");

        await StoreFixture.Withdrawn(database.Channels, account);

        Assert.That(
            (await Status(database.Channels, "canned"), await Fields(database.Channels, "canned")),
            Is.EqualTo((HealthStatus.Healthy, "feeds=2 stopped=0 unchecked=2 inAnotherBackend=0")));
    }

    [Test]
    public async Task With_a_server_that_does_not_answer_it_is_unhealthy()
    {
        var nowhere = new SqlConnectionStringBuilder
        {
            DataSource = "127.0.0.1,1",
            InitialCatalog = "MyBank",
            UserID = "mybank_channels",
            Password = "not-a-password",
            ConnectTimeout = 2,
            TrustServerCertificate = true,
        }.ConnectionString;

        Assert.That(await Status(nowhere), Is.EqualTo(HealthStatus.Unhealthy));
    }

    /// <summary>A feed of its own whose check agreed at a time.</summary>
    private static async Task<(string Account, int FeedId)> Agreed(string channels, CannedBackend backend, DateTimeOffset at)
    {
        var (account, feedId) = await StoreFixture.StartedFeed(channels);
        backend.Account(account);
        await IntakeRunTests.Run(channels, backend, feedId, time: new FakeTimeProvider(at));
        return (account, feedId);
    }

    private static async Task<HealthStatus> Status(string channels, string? backend = null) => (await Check(channels, backend)).Status;

    /// <summary>The fields of the check, in their order.</summary>
    private static async Task<string> Fields(string channels, string? backend = null) =>
        string.Join(' ', (await Check(channels, backend)).Data.Select(field => $"{field.Key}={field.Value}"));

    private static async Task<HealthReportEntry> Check(string channels, string? backend)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Channels"] = channels })
            .Build();
        var services = new ServiceCollection().AddLogging();
        services.AddHealthChecks();
        services.AddChannelsStore(configuration);
        if (backend is not null)
        {
            services.AddChannelsHostBackend(backend);
        }

        await using var provider = services.BuildServiceProvider();
        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();
        return report.Entries[FeedsHealthCheck.Name];
    }
}
