using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Channels.Feeds;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.IntakeRunTests;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH10 R24 to R27: withdrawing a feed that never agreed, and the feed that replaces it. "The feed" was started in USD for an
/// account that the backend has in NZD, and a run has stopped it.
/// </summary>
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public class FeedWithdrawingTests
{
    private const string Reason = "Started in USD, the account is in NZD";

    private readonly CannedBackend _backend = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly ListLogger<FeedWithdrawing> _log = new();
    private string _store = string.Empty;
    private string _account = string.Empty;
    private int _feedId;

    private CannedAccount Canned => _backend.Account(_account);

    [SetUp]
    public async Task StartAFeedInTheWrongCurrency()
    {
        _store = (await TestRun.SharedDatabase()).Channels;
        (_account, _feedId) = await StartedFeed(_store, "USD");
        Canned.Credit("1", 100m).Debit("2", 30m);
        Assert.That(await Run(_store, _backend, _feedId), Is.EqualTo(RunEnd.Stopped));
        Assert.That((await FeedById(_store, _feedId)).StopReason, Is.EqualTo("itemCurrency"));
        _time.Advance(TimeSpan.FromHours(1));
    }

    [Test]
    public async Task A_feed_that_never_agreed_is_withdrawn_by_one_row_and_stays_as_it_was()
    {
        var before = All(await FeedById(_store, _feedId));

        Assert.That(await Withdraw("w-1"), Is.EqualTo(WithdrawFeedOutcome.Withdrawn));

        var row = (await Withdrawals()).Single();
        Assert.That(
            (row.FeedId, row.AccountNumber, row.RequestId, row.Reason, row.WithdrawnBy, row.WithdrawnAt),
            Is.EqualTo((_feedId, _account, Mine("w-1"), Reason, "ben", Now.AddHours(1))));
        Assert.That(All(await FeedById(_store, _feedId)), Is.EqualTo(before));
        Assert.That(_log.At(LogLevel.Information).Single().Message, Does.Contain(_account).And.Contain("ben"));
    }

    [Test]
    public async Task The_same_again_is_withdrawn_and_other_content_under_the_request_id_is_refused()
    {
        await Withdraw("w-1");
        var (other, _) = await StartedFeed(_store);

        Assert.That(await Withdraw("w-1"), Is.EqualTo(WithdrawFeedOutcome.Withdrawn));
        Assert.That(await Withdraw("w-1", reason: "Another reason"), Is.EqualTo(WithdrawFeedOutcome.RequestIdReused));
        Assert.That(await Withdraw("w-1", account: other), Is.EqualTo(WithdrawFeedOutcome.RequestIdReused));

        Assert.That(await Withdrawals(), Has.Count.EqualTo(1));
        Assert.That(await Withdrawals(other), Is.Empty);
        Assert.That(_log.At(LogLevel.Information), Has.Count.EqualTo(1));
        Assert.That(_log.At(LogLevel.Warning), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Of_twenty_repeats_at_once_every_one_is_withdrawn_and_one_row_is_written()
    {
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Withdraw("w-1"))));

        Assert.That(outcomes, Has.All.EqualTo(WithdrawFeedOutcome.Withdrawn));
        Assert.That(await Withdrawals(), Has.Count.EqualTo(1));
        Assert.That(_log.At(LogLevel.Information), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task An_account_with_no_feed_and_one_whose_only_feed_is_withdrawn_have_no_feed()
    {
        Assert.That(await Withdraw("w-1", account: Account()), Is.EqualTo(WithdrawFeedOutcome.NoFeed));

        await Withdraw("w-2");
        Assert.That(await Withdraw("w-3"), Is.EqualTo(WithdrawFeedOutcome.NoFeed));
        Assert.That(await Withdrawals(), Has.Count.EqualTo(1));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task A_feed_that_has_agreed_is_never_withdrawn(bool withEntries)
    {
        var (account, feedId) = await StartedFeed(_store);
        var canned = _backend.Account(account);
        if (withEntries)
        {
            canned.Credit("1", 100m);
        }

        await Run(_store, _backend, feedId);
        canned.Balance = Money.Of(1m, canned.Currency);
        Assert.That(await Run(_store, _backend, feedId), Is.EqualTo(RunEnd.Done), "it is stopped now, and has agreed before");

        Assert.That(await Withdraw("w-1", account: account), Is.EqualTo(WithdrawFeedOutcome.HasAgreed));

        Assert.That(await Withdrawals(account), Is.Empty);
    }

    [Test]
    public async Task A_no_uses_up_no_request_id()
    {
        var account = Account();
        Assert.That(await Withdraw("w-1", account: account), Is.EqualTo(WithdrawFeedOutcome.NoFeed));

        await Start(account, "NZD");

        Assert.That(await Withdraw("w-1", account: account), Is.EqualTo(WithdrawFeedOutcome.Withdrawn));
    }

    [TestCase("w-1", "9900010000045000", Reason, WithdrawFeedOutcome.NotAnAccountNumber)]
    [TestCase("123456789012345678901234567890123456", null, Reason, WithdrawFeedOutcome.NotARequestId)]
    [TestCase("w 1", null, Reason, WithdrawFeedOutcome.NotARequestId)]
    [TestCase("w-1", null, "", WithdrawFeedOutcome.NotAReason)]
    [TestCase("w-1", null, "one\nand another", WithdrawFeedOutcome.NotAReason)]
    [TestCase("w-1", null, null, WithdrawFeedOutcome.NotAReason)]
    public async Task A_value_outside_its_form_is_refused_before_anything_is_read(string requestId, string? account, string? reason, WithdrawFeedOutcome outcome)
    {
        // The store is on a server that does not exist: a read would be a fault.
        var nowhere = new SqlConnectionStringBuilder { DataSource = "nowhere.invalid", UserID = "u", Password = "p", ConnectTimeout = 1 }.ConnectionString;
        var withdrawing = new FeedWithdrawing(Contexts(nowhere), _time, _log);

        Assert.That(await withdrawing.Withdraw(requestId, account ?? _account, reason ?? new string('x', 141), "ben", CancellationToken.None), Is.EqualTo(outcome));
    }

    [Test]
    public async Task A_reason_of_140_code_points_is_kept_whole()
    {
        var longest = string.Concat(Enumerable.Repeat("\U0001F3E6", 140));

        Assert.That(await Withdraw("w-1", reason: longest), Is.EqualTo(WithdrawFeedOutcome.Withdrawn));

        Assert.That((await Withdrawals()).Single().Reason, Is.EqualTo(longest));
    }

    // ---- R26: the feed that replaces one ----

    [Test]
    public async Task After_the_withdrawal_a_feed_is_started_again_from_the_first_movement_and_replaces_the_withdrawn_one()
    {
        await Withdraw("w-1");

        Assert.That(await Start(_account, "NZD"), Is.EqualTo(StartFeedOutcome.Started));

        var feeds = await FeedsOf(_store, _account);
        Assert.That(feeds.Select(feed => (feed.Currency.Code, feed.Replaces)), Is.EqualTo(new[] { ("USD", (int?)null), ("NZD", _feedId) }));
        Assert.That((feeds[1].IntakePosition, feeds[1].LastSequenceNumber, feeds[1].StopReason), Is.EqualTo(((string?)null, 0L, (string?)null)));
        Assert.That(await Run(_store, _backend, feeds[1].FeedId), Is.EqualTo(RunEnd.Done));
        Assert.That((await Entries(_store, feeds[1].FeedId)).Select(entry => entry.SourceId), Is.EqualTo(new[] { "1", "2" }));
        Assert.That((await FeedById(_store, feeds[1].FeedId)).ServingLimit, Is.EqualTo(2));
        Assert.That(await Start(_account, "NZD"), Is.EqualTo(StartFeedOutcome.AlreadyStarted));
        Assert.That(await Start(_account, "USD"), Is.EqualTo(StartFeedOutcome.CurrencyDiffers));
        await Invariants.Hold(_store, feeds[1].FeedId);
    }

    [Test]
    public async Task A_feed_that_replaces_one_can_be_withdrawn_and_replaced_too()
    {
        await Withdraw("w-1");
        await Start(_account, "USD");
        Assert.That(await Withdraw("w-2"), Is.EqualTo(WithdrawFeedOutcome.Withdrawn));

        Assert.That(await Start(_account, "NZD"), Is.EqualTo(StartFeedOutcome.Started));

        var feeds = await FeedsOf(_store, _account);
        Assert.That(feeds.Select(feed => feed.Replaces), Is.EqualTo(new int?[] { null, feeds[0].FeedId, feeds[1].FeedId }));
        Assert.That((await Withdrawals()).Select(row => row.FeedId), Is.EqualTo(new[] { feeds[0].FeedId, feeds[1].FeedId }));
    }

    [Test]
    public async Task The_first_request_sent_again_after_the_new_feed_is_withdrawn_and_the_new_feed_is_live()
    {
        await Withdraw("w-1");
        await Start(_account, "NZD");

        Assert.That(await Withdraw("w-1"), Is.EqualTo(WithdrawFeedOutcome.Withdrawn));

        Assert.That(await Withdrawals(), Has.Count.EqualTo(1));
        Assert.That(await Start(_account, "NZD"), Is.EqualTo(StartFeedOutcome.AlreadyStarted));
    }

    [Test]
    public async Task Of_twenty_requests_at_once_one_starts_the_feed_that_replaces_the_withdrawn_one()
    {
        await Withdraw("w-1");

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Start(_account, "NZD"))));

        Assert.That(outcomes.Count(outcome => outcome == StartFeedOutcome.Started), Is.EqualTo(1));
        Assert.That(outcomes.Count(outcome => outcome == StartFeedOutcome.AlreadyStarted), Is.EqualTo(19));
        Assert.That(await FeedsOf(_store, _account), Has.Count.EqualTo(2));
    }

    // ---- R25 and R27: a withdrawal and a run of intake at once ----

    [Test]
    public async Task A_withdrawal_waits_for_the_transaction_of_a_run()
    {
        await using var connection = new SqlConnection(_store);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand($"SELECT FeedId FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = {_feedId}", connection, transaction);
        await command.ExecuteScalarAsync();

        var withdrawal = Task.Run(() => Withdraw("w-1"));
        await Task.Delay(300);
        Assert.That(withdrawal.IsCompleted, Is.False);
        await transaction.RollbackAsync();

        Assert.That(await withdrawal, Is.EqualTo(WithdrawFeedOutcome.Withdrawn));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task A_run_whose_transaction_comes_after_the_withdrawal_writes_nothing_and_ends(bool unknown)
    {
        var (account, feedId) = await StartedFeed(_store);
        var canned = _backend.Account(account).Credit("1", 1m);
        canned.Unknown = unknown;
        canned.Before = _ => Withdraw("w-1", account: account);
        var before = All(await FeedById(_store, feedId));

        Assert.That(await Run(_store, _backend, feedId), Is.EqualTo(RunEnd.Withdrawn));

        Assert.That(All(await FeedById(_store, feedId)), Is.EqualTo(before));
        Assert.That(await Entries(_store, feedId), Is.Empty);
        Assert.That(await Checks(_store, feedId), Is.Empty);
        Assert.That(await Withdrawals(account), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Of_twenty_withdrawals_and_twenty_runs_at_once_the_feed_has_agreed_or_is_withdrawn_and_never_both()
    {
        for (var round = 0; round < 3; round++)
        {
            var (account, feedId) = await StartedFeed(_store);
            _backend.Account(account).Credit("1", 1m);
            var requests = Enumerable.Range(0, 20).Select(n => $"w-{round}-{n}").ToList();

            var runs = Enumerable.Range(0, 20).Select(_ => Task.Run(() => Run(_store, _backend, feedId))).ToList();
            var outcomes = await Task.WhenAll(requests.Select(request => Task.Run(() => Withdraw(request, account: account))));
            await Task.WhenAll(runs);

            var agreed = (await FeedById(_store, feedId)).LastAgreedCheckAt is not null;
            Assert.That(await Withdrawals(account), Has.Count.EqualTo(agreed ? 0 : 1));
            Assert.That(await Checks(_store, feedId), agreed ? Is.Not.Empty : Is.Empty);
            Assert.That(
                outcomes,
                agreed
                    ? Has.All.EqualTo(WithdrawFeedOutcome.HasAgreed)
                    : Has.Exactly(1).EqualTo(WithdrawFeedOutcome.Withdrawn).And.Exactly(19).EqualTo(WithdrawFeedOutcome.NoFeed));
        }
    }

    private Task<WithdrawFeedOutcome> Withdraw(string requestId, string? account = null, string reason = Reason) =>
        new FeedWithdrawing(Contexts(_store), _time, _log).Withdraw(Mine(requestId), account ?? _account, reason, "ben", CancellationToken.None);

    /// <summary>A request id that no other test uses: the store keeps each one once.</summary>
    private string Mine(string requestId) => $"{requestId}-{_feedId}";

    private Task<StartFeedOutcome> Start(string account, string currency) => new FeedStarting(Contexts(_store), _time).Start(account, currency, "ana", CancellationToken.None);

    private async Task<IReadOnlyList<FeedWithdrawalRecord>> Withdrawals(string? account = null)
    {
        var of = account ?? _account;
        await using var context = Contexts(_store).Create();
        return await context.FeedWithdrawals.AsNoTracking().Where(row => row.AccountNumber == of).OrderBy(row => row.FeedId).ToListAsync();
    }
}
