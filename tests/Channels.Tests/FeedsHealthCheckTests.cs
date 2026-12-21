using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MyBank.Channels.Health;
using MyBank.Channels.Tests.Support;
using MyBank.Testing;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R47: the health check channels:feeds, each on a fresh database.</summary>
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

    private static async Task<HealthStatus> Status(string channels)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Channels"] = channels })
            .Build();
        var services = new ServiceCollection().AddLogging();
        services.AddHealthChecks();
        services.AddChannelsStore(configuration);
        await using var provider = services.BuildServiceProvider();
        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();
        return report.Entries[FeedsHealthCheck.Name].Status;
    }
}
