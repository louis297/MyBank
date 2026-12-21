using Microsoft.Extensions.Logging;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.IntakeRunTests;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R46: the alert when a feed stops, while it stays stopped, and when it starts again.</summary>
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

    [Test]
    public async Task The_same_reason_again_logs_a_warning_another_reason_an_error_and_neither_counts_and_a_start_logs_information()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Balance = Money.Of(2m, Nzd);
        await Run(database.Channels, backend, feedId);

        using (var again = new Alerts())
        {
            await Run(database.Channels, backend, feedId, alerts: again.Feed);
            Assert.That(again.Log.At(LogLevel.Warning), Has.Count.EqualTo(1));
            Assert.That(again.Log.At(LogLevel.Error), Is.Empty);
            Assert.That(again.Stops, Is.Empty);
        }

        canned.Add(new UnreadableItem("no amount", canned.Source("2")));
        using (var other = new Alerts())
        {
            await Run(database.Channels, backend, feedId, alerts: other.Feed);
            Assert.That(other.Log.At(LogLevel.Error), Has.Count.EqualTo(1));
            Assert.That(other.Stops, Is.Empty);
        }

        canned.Replace(1, canned.MovementOf("2", Direction.Credit, 1m));
        using var started = new Alerts();
        await Run(database.Channels, backend, feedId, alerts: started.Feed);
        Assert.That(started.Log.At(LogLevel.Information), Has.Count.EqualTo(1));
        Assert.That(started.Log.At(LogLevel.Information).Single().Message, Does.Contain(account));
        Assert.That(started.Log.Entries.Where(entry => entry.Level >= LogLevel.Warning), Is.Empty);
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

    private sealed class StoppingTime(CancellationTokenSource stop) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            stop.Cancel();
            return Now;
        }
    }
}
