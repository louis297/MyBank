using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.IntakeRunTests;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH7 R29: the two gauges of a feed, recorded at the end of each run of intake, however it ended.</summary>
public class IntakeGaugeTests
{
    private const string Stopped = "mybank.channels.feed.stopped";
    private const string Age = "mybank.channels.feed.last_agreed_check.age";

    [Test]
    public async Task The_age_grows_from_run_to_run_while_the_backend_is_out_of_reach()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m);
        var time = new FakeTimeProvider(Now);
        using var alerts = new Alerts();

        await Run(database.Channels, backend, feedId, time: time, alerts: alerts.Feed);
        Assert.That(alerts.Gauge(Stopped), Is.EqualTo(new[] { (account, 0L) }));
        Assert.That(alerts.Gauge(Age), Is.EqualTo(new[] { (account, 0L) }));

        time.Advance(TimeSpan.FromSeconds(90));
        backend.Account(account).Unreachable = "down";
        await Run(database.Channels, backend, feedId, time: time, alerts: alerts.Feed);
        Assert.That(alerts.Gauge(Stopped), Is.EqualTo(new[] { (account, 0L) }));
        Assert.That(alerts.Gauge(Age), Is.EqualTo(new[] { (account, 90L) }));
    }

    [Test]
    public async Task A_run_that_stops_the_feed_gives_1_and_the_run_that_starts_it_again_0()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Balance = Money.Of(2m, Currency.FromCode("NZD"));
        using var alerts = new Alerts();

        await Run(database.Channels, backend, feedId, alerts: alerts.Feed);
        Assert.That(alerts.Gauge(Stopped), Is.EqualTo(new[] { (account, 1L) }));

        canned.Balance = null;
        await Run(database.Channels, backend, feedId, alerts: alerts.Feed);
        Assert.That(alerts.Gauge(Stopped), Is.EqualTo(new[] { (account, 0L) }));
    }

    [Test]
    public async Task A_feed_with_no_check_that_agreed_has_no_age_also_after_a_fault()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Throws = new InvalidOperationException("broken adapter");
        using var alerts = new Alerts();

        await Run(database.Channels, backend, feedId, alerts: alerts.Feed);

        Assert.That(alerts.Gauge(Stopped), Is.EqualTo(new[] { (account, 0L) }));
        Assert.That(alerts.Gauge(Age), Is.Empty);
    }

    [Test]
    public async Task Two_feeds_give_two_values_each_with_its_own_account()
    {
        var database = await TestRun.SharedDatabase();
        var (agreed, agreedId) = await StartedFeed(database.Channels);
        var (unknown, unknownId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(agreed);
        using var alerts = new Alerts();

        await Run(database.Channels, backend, agreedId, alerts: alerts.Feed);
        await Run(database.Channels, backend, unknownId, alerts: alerts.Feed);

        Assert.That(alerts.Gauge(Stopped), Is.EquivalentTo(new[] { (agreed, 0L), (unknown, 1L) }));
        Assert.That(alerts.Gauge(Age), Is.EqualTo(new[] { (agreed, 0L) }));
    }
}
