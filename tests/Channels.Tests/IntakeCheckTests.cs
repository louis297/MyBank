using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.IntakePageTests;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R42 to R45: the backend balance check, the serving limit, and the stopped feed.</summary>
public class IntakeCheckTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public void The_check_agrees_on_the_same_money_differs_by_a_cent_and_compares_no_other_currency()
    {
        Assert.That(BalanceCheck.Compare(Money.Of(75.50m, Nzd), Money.Of(75.5m, Nzd)), Is.EqualTo(CheckResult.Agreed));
        Assert.That(BalanceCheck.Compare(Money.Of(75.50m, Nzd), Money.Of(75.49m, Nzd)), Is.EqualTo(CheckResult.Differs));
        Assert.That(BalanceCheck.Compare(Money.Of(75.50m, Nzd), Money.Of(75.50m, Currency.FromCode("USD"))), Is.EqualTo(CheckResult.OtherCurrency));
    }

    [Test]
    public async Task A_check_that_agrees_moves_the_serving_limit_and_is_written()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 100m).Debit("2", 30m).Credit("3", 5.50m);

        await Run(database.Channels, backend, feedId);

        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.ServingLimit, Is.EqualTo(3));
        Assert.That(feed.StoppedSince, Is.Null);
        var check = (await Checks(database.Channels, feedId)).Single();
        Assert.That(check.SequenceNumber, Is.EqualTo(3));
        Assert.That(check.StatementBalance, Is.EqualTo(Money.Of(75.50m, Nzd)));
        Assert.That(check.BackendBalance, Is.EqualTo(Money.Of(75.50m, Nzd)));
        Assert.That(check.CheckedAt, Is.EqualTo(Now));
    }

    [Test]
    public async Task A_check_that_differs_by_a_cent_stops_the_feed_and_the_entries_stay_unserved()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 100m).Debit("2", 30m).Credit("3", 5.50m);
        canned.Balance = Money.Of(75.49m, Nzd);

        await Run(database.Channels, backend, feedId);

        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(3));
        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.ServingLimit, Is.Zero);
        Assert.That(feed.StoppedSince, Is.EqualTo(Now));
        Assert.That(feed.StopReason, Is.EqualTo("balanceDiffers"));
        Assert.That(feed.StopItemId, Is.Null);
        var check = (await Checks(database.Channels, feedId)).Single();
        Assert.That(check.StatementBalance, Is.EqualTo(Money.Of(75.50m, Nzd)));
        Assert.That(check.BackendBalance, Is.EqualTo(Money.Of(75.49m, Nzd)));
    }

    [Test]
    public async Task A_feed_stopped_later_keeps_its_limit_goes_on_taking_in_and_starts_again_when_a_check_agrees()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var time = new FakeTimeProvider(Now);
        var canned = backend.Account(account).Credit("1", 1m).Credit("2", 2m).Credit("3", 3m);
        await Run(database.Channels, backend, feedId, time: time);

        canned.Credit("4", 4m).Credit("5", 5m).Balance = Money.Of(14m, Nzd);
        time.Advance(TimeSpan.FromMinutes(1));
        await Run(database.Channels, backend, feedId, time: time);
        var stopped = await FeedById(database.Channels, feedId);
        Assert.That(stopped.ServingLimit, Is.EqualTo(3));
        Assert.That(stopped.LastSequenceNumber, Is.EqualTo(5));
        Assert.That(stopped.StoppedSince, Is.EqualTo(Now.AddMinutes(1)));

        canned.Credit("6", 6m).Balance = Money.Of(20m, Nzd);
        time.Advance(TimeSpan.FromMinutes(1));
        await Run(database.Channels, backend, feedId, time: time);
        var still = await FeedById(database.Channels, feedId);
        Assert.That(still.LastSequenceNumber, Is.EqualTo(6));
        Assert.That(still.ServingLimit, Is.EqualTo(3));
        Assert.That(still.StoppedSince, Is.EqualTo(Now.AddMinutes(1)));
        Assert.That(await Checks(database.Channels, feedId), Has.Count.EqualTo(3));

        canned.Balance = null;
        await Run(database.Channels, backend, feedId, time: time);
        var started = await FeedById(database.Channels, feedId);
        Assert.That(started.ServingLimit, Is.EqualTo(6));
        Assert.That(started.StoppedSince, Is.Null);
        Assert.That(started.StopReason, Is.Null);
        await Invariants.Hold(database.Channels, feedId);
    }

    /// <summary>CH3 R26: the time of the last check that agreed.</summary>
    [Test]
    public async Task A_check_that_agrees_writes_its_time_on_the_feed_and_one_that_does_not_leaves_it()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var time = new FakeTimeProvider(Now.AddMilliseconds(900));
        var canned = backend.Account(account).Credit("1", 1m);
        Assert.That((await FeedById(database.Channels, feedId)).LastAgreedCheckAt, Is.Null, "before the first run");

        await Run(database.Channels, backend, feedId, time: time);
        Assert.That((await FeedById(database.Channels, feedId)).LastAgreedCheckAt, Is.EqualTo(Now.AddMilliseconds(900)));
        Assert.That((await Checks(database.Channels, feedId)).Single().CheckedAt, Is.EqualTo(Now.AddMilliseconds(900)));

        time.Advance(TimeSpan.FromMinutes(1));
        await Run(database.Channels, backend, feedId, time: time);
        var agreed = Now.AddMilliseconds(900).AddMinutes(1);
        Assert.That((await FeedById(database.Channels, feedId)).LastAgreedCheckAt, Is.EqualTo(agreed), "after a run that agrees and appends nothing");

        canned.Balance = Money.Of(2m, Nzd);
        time.Advance(TimeSpan.FromMinutes(1));
        await Run(database.Channels, backend, feedId, time: time);
        Assert.That((await FeedById(database.Channels, feedId)).LastAgreedCheckAt, Is.EqualTo(agreed), "after a run whose check differs");

        canned.Balance = Money.Of(1m, Currency.FromCode("USD"));
        await Run(database.Channels, backend, feedId, time: time);
        Assert.That((await FeedById(database.Channels, feedId)).LastAgreedCheckAt, Is.EqualTo(agreed), "after a run with no comparison");
    }

    [Test]
    public async Task A_feed_whose_first_check_differs_has_no_time_of_a_check_that_agreed()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m).Balance = Money.Of(2m, Nzd);

        await Run(database.Channels, backend, feedId);

        Assert.That((await FeedById(database.Channels, feedId)).LastAgreedCheckAt, Is.Null);
    }

    [Test]
    public async Task A_backend_balance_in_another_currency_stops_the_feed_and_writes_no_check()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 75.50m).Balance = Money.Of(75.50m, Currency.FromCode("USD"));

        await Run(database.Channels, backend, feedId);

        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.StopReason, Is.EqualTo("balanceCurrency"));
        Assert.That(feed.ServingLimit, Is.Zero);
        Assert.That(await Checks(database.Channels, feedId), Is.Empty);
    }

    [Test]
    public async Task The_reason_changes_and_the_instant_stays()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var time = new FakeTimeProvider(Now);
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Balance = Money.Of(2m, Nzd);
        await Run(database.Channels, backend, feedId, time: time);
        canned.Add(new UnreadableItem("no amount", canned.Source("2")));
        time.Advance(TimeSpan.FromMinutes(1));

        await Run(database.Channels, backend, feedId, time: time);

        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.StopReason, Is.EqualTo("itemUnreadable"));
        Assert.That(feed.StopItemId, Is.EqualTo("2"));
        Assert.That(feed.StoppedSince, Is.EqualTo(Now));
    }

    [Test]
    public async Task An_item_put_right_is_taken_in_and_the_check_that_agrees_starts_the_feed_again()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account);
        canned.Credit("1", 1m).Add(new UnreadableItem("no amount", canned.Source("2")));
        await Run(database.Channels, backend, feedId);
        canned.Replace(1, canned.MovementOf("2", Direction.Credit, 2m));

        await Run(database.Channels, backend, feedId);

        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.StoppedSince, Is.Null);
        Assert.That(feed.ServingLimit, Is.EqualTo(2));
    }

    [Test]
    public async Task A_stopped_feed_does_not_stop_another()
    {
        var database = await TestRun.SharedDatabase();
        var (stoppedAccount, stoppedFeed) = await StartedFeed(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(stoppedAccount).Credit("1", 1m).Balance = Money.Of(9m, Nzd);
        backend.Account(account).Credit("1", 1m);

        await Run(database.Channels, backend, stoppedFeed);
        await Run(database.Channels, backend, feedId);

        Assert.That((await FeedById(database.Channels, stoppedFeed)).StopReason, Is.EqualTo("balanceDiffers"));
        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.ServingLimit, Is.EqualTo(1));
        Assert.That(feed.StoppedSince, Is.Null);
    }
}
