using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.IntakeRunTests;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R46 and CH11 R16: the alert when a feed stops, while it stays stopped, and when it starts again. The alerts of a test are one worker's.</summary>
public class IntakeAlertTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task A_check_that_differs_logs_one_error_with_both_balances_and_counts_one_stop()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 100m).Debit("2", 30m).Credit("3", 5.50m).Balance = Money.Of(75.49m, Nzd);
        using var alerts = new Alerts();

        await Run(database.Channels, backend, feedId, alerts: alerts.Feed);

        var error = alerts.Log.At(LogLevel.Error).Single();
        Assert.That(error.Message, Does.Contain(account).And.Contain("balanceDiffers").And.Contain("75.50 NZD").And.Contain("75.49 NZD"));
        Assert.That(alerts.Stops, Is.EqualTo(new[] { (1L, (string?)"balanceDiffers") }));
    }

    [Test]
    public async Task An_item_that_cannot_be_taken_in_logs_its_source_reference_and_the_adapters_text()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account);
        canned.Add(new UnreadableItem("an amount of 1.005 NZD", canned.Source("9")));
        using var alerts = new Alerts();

        await Run(database.Channels, backend, feedId, alerts: alerts.Feed);

        var error = alerts.Log.At(LogLevel.Error).Single();
        Assert.That(error.Message, Does.Contain(account).And.Contain("itemUnreadable").And.Contain("canned:9").And.Contain("an amount of 1.005 NZD"));
        Assert.That(alerts.Stops, Is.EqualTo(new[] { (1L, (string?)"itemUnreadable") }));
    }

    /// <summary>One worker, which tells of each stop once (CH11 R16).</summary>
    [Test]
    public async Task The_same_reason_again_logs_a_warning_another_reason_an_error_and_neither_counts_and_a_start_logs_information()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Balance = Money.Of(2m, Nzd);
        using var worker = new Alerts();

        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        Assert.That(Levels(worker), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Warning }));

        canned.Add(new UnreadableItem("no amount", canned.Source("2")));
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        Assert.That(Levels(worker).Skip(2), Is.EqualTo(new[] { LogLevel.Error }));
        Assert.That(worker.Log.Entries[2].Message, Does.Contain("itemUnreadable").And.Contain("canned:2"));
        Assert.That(worker.Stops, Is.EqualTo(new[] { (1L, (string?)"balanceDiffers") }), "a feed that was stopped does not stop again");

        canned.Replace(1, canned.MovementOf("2", Direction.Credit, 1m));
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        Assert.That(Levels(worker).Skip(3), Is.EqualTo(new[] { LogLevel.Information }));
        Assert.That(worker.Log.Entries[3].Message, Does.Contain(account));
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        Assert.That(worker.Log.Entries, Has.Count.EqualTo(4), "a feed that is not stopped is not spoken of");

        canned.Balance = Money.Of(9m, Nzd);
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        Assert.That(Levels(worker).Skip(4), Is.EqualTo(new[] { LogLevel.Error }), "stopped once more, for the first reason");
        Assert.That(worker.Stops, Is.EqualTo(new[] { (1L, (string?)"balanceDiffers"), (1L, "balanceDiffers") }));
    }

    // ---- CH11 R16: a stop that this worker has not told of ----

    /// <summary>The worker that stopped the feed died after its transaction and before its alert: nobody reads what it said here.</summary>
    [Test]
    public async Task A_worker_that_finds_a_feed_stopped_tells_of_it_once_and_counts_no_stop()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m).Balance = Money.Of(2m, Nzd);
        await Run(database.Channels, backend, feedId);
        using var worker = new Alerts();

        await Run(database.Channels, backend, feedId, alerts: worker.Feed);

        Assert.That(Levels(worker), Is.EqualTo(new[] { LogLevel.Error }));
        Assert.That(worker.Log.Entries[0].Message, Does.Contain(account).And.Contain("balanceDiffers").And.Contain("1.00 NZD").And.Contain("2.00 NZD"));
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        Assert.That(Levels(worker), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Warning }));
        Assert.That(worker.Stops, Is.Empty);
    }

    [Test]
    public async Task A_worker_that_finds_a_feed_stopped_at_an_item_names_the_item([Values] bool isReached)
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account);
        canned.Add(canned.MovementOf("7", Direction.Credit, 1m, currency: "USD"));
        await Run(database.Channels, backend, feedId);
        using var worker = new Alerts();

        // With no word of the backend the run changes nothing, and tells of what the feed's row holds.
        canned.Unreachable = isReached ? null : "the canned backend is out of reach";
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);

        Assert.That(Levels(worker), Is.EqualTo(new[] { LogLevel.Error }));
        Assert.That(worker.Log.Entries[0].Message, Does.Contain(account).And.Contain("itemCurrency").And.Contain("canned:7"));
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        Assert.That(Levels(worker), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Warning }));
        Assert.That(worker.Stops, Is.Empty);
    }

    [Test]
    public async Task Of_two_workers_on_one_store_each_tells_of_a_stopped_feed_once()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m).Balance = Money.Of(2m, Nzd);
        using var first = new Alerts();
        using var second = new Alerts();

        for (var run = 0; run < 2; run++)
        {
            await Run(database.Channels, backend, feedId, alerts: first.Feed);
            await Run(database.Channels, backend, feedId, alerts: second.Feed);
        }

        Assert.That((Levels(first), Levels(second)), Is.EqualTo((new[] { LogLevel.Error, LogLevel.Warning }, new[] { LogLevel.Error, LogLevel.Warning })));
        Assert.That((first.Stops.Count, second.Stops.Count), Is.EqualTo((1, 0)), "one of them stopped it");
    }

    /// <summary>Another worker started the feed again between two runs of this one, and then it stopped once more.</summary>
    [Test]
    public async Task A_worker_forgets_a_stop_that_another_worker_has_ended()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Balance = Money.Of(2m, Nzd);
        using var worker = new Alerts();
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);
        canned.Balance = Money.Of(1m, Nzd);
        await Run(database.Channels, backend, feedId);
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);

        canned.Balance = Money.Of(3m, Nzd);
        await Run(database.Channels, backend, feedId);
        await Run(database.Channels, backend, feedId, alerts: worker.Feed);

        Assert.That(Levels(worker), Is.EqualTo(new[] { LogLevel.Error, LogLevel.Error }));
        Assert.That(worker.Stops, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task No_alert_is_raised_for_a_stop_whose_transaction_was_rolled_back()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Add(new UnreadableItem("no amount", null));
        using var alerts = new Alerts();
        using var stop = new CancellationTokenSource();

        Assert.That(
            () => Run(database.Channels, backend, feedId, time: new StoppingTime(stop), cancellationToken: stop.Token, alerts: alerts.Feed),
            Throws.InstanceOf<OperationCanceledException>());

        Assert.That((await FeedById(database.Channels, feedId)).StoppedSince, Is.Null);
        Assert.That(alerts.Log.Entries, Is.Empty);
        Assert.That(alerts.Stops, Is.Empty);
    }

    private static LogLevel[] Levels(Alerts worker) => [.. worker.Log.Entries.Select(entry => entry.Level)];

    private sealed class StoppingTime(CancellationTokenSource stop) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            stop.Cancel();
            return Now;
        }
    }
}
