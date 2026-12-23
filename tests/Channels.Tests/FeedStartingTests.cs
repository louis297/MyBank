using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Feeds;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R27 and R28: starting a feed, a repeat that is harmless, and what is refused.</summary>
public class FeedStartingTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task For_an_account_with_no_feed_the_feed_is_started_at_the_first_activity()
    {
        var database = await TestRun.SharedDatabase();
        var account = Account();

        var outcome = await Starting(database.Channels, new FakeTimeProvider(Now)).Start(account, "NZD", "ana", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(StartFeedOutcome.Started));
        var feed = await Feed(database.Channels, account);
        Assert.That(feed, Is.Not.Null);
        Assert.That(feed!.Currency, Is.EqualTo(Nzd));
        Assert.That(feed.StartedBy, Is.EqualTo("ana"));
        Assert.That(feed.StartedAt, Is.EqualTo(Now));
        Assert.That(feed.IntakePosition, Is.Null);
        Assert.That(feed.LastSequenceNumber, Is.Zero);
        Assert.That(feed.LastStatementBalance, Is.EqualTo(Money.Zero(Nzd)));
        Assert.That(feed.ServingLimit, Is.Zero);
        Assert.That(feed.StoppedSince, Is.Null);
        Assert.That(feed.StopReason, Is.Null);
    }

    [Test]
    public async Task The_same_request_again_is_already_started_and_changes_nothing()
    {
        var database = await TestRun.SharedDatabase();
        var account = Account();
        var time = new FakeTimeProvider(Now);
        await Starting(database.Channels, time).Start(account, "NZD", "ana", CancellationToken.None);
        time.Advance(TimeSpan.FromHours(1));

        var outcome = await Starting(database.Channels, time).Start(account, "NZD", "ben", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(StartFeedOutcome.AlreadyStarted));
        var feed = await Feed(database.Channels, account);
        Assert.That(feed!.StartedBy, Is.EqualTo("ana"));
        Assert.That(feed.StartedAt, Is.EqualTo(Now));
    }

    [Test]
    public async Task The_same_account_in_another_currency_is_currency_differs_and_changes_nothing()
    {
        var database = await TestRun.SharedDatabase();
        var account = Account();
        await Starting(database.Channels, new FakeTimeProvider(Now)).Start(account, "NZD", "ana", CancellationToken.None);

        var outcome = await Starting(database.Channels, new FakeTimeProvider(Now)).Start(account, "USD", "ana", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(StartFeedOutcome.CurrencyDiffers));
        Assert.That((await Feed(database.Channels, account))!.Currency, Is.EqualTo(Nzd));
    }

    [Test]
    public async Task A_code_that_is_no_currency_is_refused_and_no_feed_is_written()
    {
        var database = await TestRun.SharedDatabase();
        var account = Account();

        var outcome = await Starting(database.Channels, new FakeTimeProvider(Now)).Start(account, "XXX", "ana", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(StartFeedOutcome.NotACurrency));
        Assert.That(await Feed(database.Channels, account), Is.Null);
    }

    [Test]
    public async Task Text_that_is_no_account_number_is_refused_and_no_feed_is_written()
    {
        var database = await TestRun.SharedDatabase();

        var outcome = await Starting(database.Channels, new FakeTimeProvider(Now)).Start("9900010000045000", "NZD", "ana", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(StartFeedOutcome.NotAnAccountNumber));
        Assert.That(await Feed(database.Channels, "9900010000045000"), Is.Null);
    }

    [Test]
    public async Task Of_twenty_requests_at_once_one_starts_the_feed_and_nineteen_are_repeats()
    {
        var database = await TestRun.SharedDatabase();
        var account = Account();
        var starting = Starting(database.Channels, new FakeTimeProvider(Now));

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => starting.Start(account, "NZD", "ana", CancellationToken.None))));

        Assert.That(outcomes.Count(outcome => outcome == StartFeedOutcome.Started), Is.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome == StartFeedOutcome.AlreadyStarted), Is.EqualTo(19));
        await using var context = Contexts(database.Channels).Create();
        Assert.That(context.Feeds.Count(feed => feed.AccountNumber == account), Is.EqualTo(1));
    }

    [TestCase("JPY")]
    [TestCase("KWD")]
    public async Task A_feed_in_a_currency_with_another_minor_unit_is_started(string code)
    {
        var database = await TestRun.SharedDatabase();
        var account = Account();

        var outcome = await Starting(database.Channels, new FakeTimeProvider(Now)).Start(account, code, "ana", CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(StartFeedOutcome.Started));
        Assert.That((await Feed(database.Channels, account))!.LastStatementBalance, Is.EqualTo(Money.Zero(Currency.FromCode(code))));
    }

    [Test]
    public async Task It_waits_for_no_run_of_intake_on_another_account()
    {
        await using var database = await TestRun.FreshDatabase();
        await StartedFeed(database.Channels);
        await StartedFeed(database.Channels);
        await using var connection = new SqlConnection(database.Channels);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand("UPDATE channels.Feed SET LastSequenceNumber = LastSequenceNumber", connection, transaction);
        await command.ExecuteNonQueryAsync();
        var starting = new FeedStarting(ChannelsStore.Contexts(database.Channels, lockTimeout: TimeSpan.FromMilliseconds(200)), new FakeTimeProvider(Now));

        Assert.That(await starting.Start(Account(), "NZD", "ana", CancellationToken.None), Is.EqualTo(StartFeedOutcome.Started));
    }

    private static FeedStarting Starting(string connectionString, TimeProvider time) => new(Contexts(connectionString), time);
}
