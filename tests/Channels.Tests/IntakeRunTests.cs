using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R33, R34, R40 and R41: a run of intake over one feed, from its position to the end of the activity.</summary>
public class IntakeRunTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task A_run_takes_five_pages_in_moves_the_position_five_times_and_checks_once()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account);
        canned.PageSize = 2;
        for (var n = 1; n <= 10; n++)
        {
            canned.Credit(n.ToString(System.Globalization.CultureInfo.InvariantCulture), n);
        }

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Done));

        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(10));
        Assert.That(canned.Calls, Is.EqualTo(5));
        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.IntakePosition, Is.EqualTo("after:10"));
        Assert.That(feed.ServingLimit, Is.EqualTo(10));
        Assert.That(await Checks(database.Channels, feedId), Has.Count.EqualTo(1));
        await Invariants.Hold(database.Channels, feedId);

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Done));
        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(10));
        Assert.That(await Checks(database.Channels, feedId), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task An_account_with_no_activity_gets_one_check_of_zero_against_zero()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account);

        await Run(database.Channels, backend, feedId);

        Assert.That(await Entries(database.Channels, feedId), Is.Empty);
        var check = (await Checks(database.Channels, feedId)).Single();
        Assert.That((check.SequenceNumber, check.StatementBalance, check.BackendBalance), Is.EqualTo((0L, Money.Zero(Nzd), Money.Zero(Nzd))));
        Assert.That((await FeedById(database.Channels, feedId)).ServingLimit, Is.Zero);
    }

    [Test]
    public async Task An_unreachable_backend_changes_nothing_and_logs_one_warning()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m).Unreachable = "no answer in time";
        var log = new ListLogger<IntakeRun>();

        Assert.That(await Run(database.Channels, backend, feedId, log), Is.EqualTo(RunEnd.Unreachable));

        await AssertUnchanged(database.Channels, feedId);
        var warning = log.At(LogLevel.Warning).Single();
        Assert.That(warning.Message, Does.Contain(account).And.Contain("no answer in time"));
    }

    [Test]
    public async Task Unreachable_at_the_third_page_keeps_two_pages_and_the_next_run_takes_the_rest_and_checks()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m).Credit("2", 2m).Credit("3", 3m).Credit("4", 4m).Credit("5", 5m).Credit("6", 6m);
        canned.PageSize = 2;
        canned.Override = position => position?.Text == "after:4" ? new ActivityAnswer.Unreachable("down") : null;

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Unreachable));
        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(4));
        var behind = await FeedById(database.Channels, feedId);
        Assert.That(behind.IntakePosition, Is.EqualTo("after:4"));
        Assert.That(behind.ServingLimit, Is.Zero);
        Assert.That(await Checks(database.Channels, feedId), Is.Empty);

        canned.Override = null;
        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Done));
        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(6));
        Assert.That((await FeedById(database.Channels, feedId)).ServingLimit, Is.EqualTo(6));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task An_unknown_account_stops_the_feed_and_a_later_check_that_agrees_starts_it_again()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Unknown = true;

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Stopped));
        var stopped = await FeedById(database.Channels, feedId);
        Assert.That(stopped.StopReason, Is.EqualTo("unknownAccount"));
        Assert.That(stopped.StoppedSince, Is.EqualTo(Now));

        canned.Unknown = false;
        await Run(database.Channels, backend, feedId);
        var started = await FeedById(database.Channels, feedId);
        Assert.That(started.StoppedSince, Is.Null);
        Assert.That(started.ServingLimit, Is.EqualTo(1));
    }

    private static IEnumerable<TestCaseData> Faults()
    {
        yield return new TestCaseData(new Action<CannedAccount>(canned => canned.Throws = new InvalidOperationException("the adapter broke")))
            .SetName("The canned backend throws");
        yield return new TestCaseData(new Action<CannedAccount>(canned =>
                canned.Override = position => new ActivityAnswer.Found(ActivityPage.Of([canned.MovementOf("3", Direction.Credit, 3m)], position, isLast: false, balance: null))))
            .SetName("A page that is not the last comes with the position it was asked after");
        yield return new TestCaseData(new Action<CannedAccount>(canned =>
                canned.Override = _ => new ActivityAnswer.Found(ActivityPage.Of([], null, isLast: true, Money.Of(3m, Nzd)))))
            .SetName("A page with no position after one was asked after");
        yield return new TestCaseData(new Action<CannedAccount>(canned =>
                canned.Override = position => new ActivityAnswer.Found(ActivityPage.Of(
                    [Movement.Of(SourceReference.Of("other", "3"), Direction.Credit, Money.Of(3m, Nzd), CannedAccount.DefaultDate, CannedAccount.DefaultDate, MovementKind.Ordinary)],
                    IntakePosition.Of("after:3"), isLast: true, Money.Of(6m, Nzd)))))
            .SetName("An item whose source reference names another backend");
    }

    [TestCaseSource(nameof(Faults))]
    public async Task A_fault_changes_nothing_stops_no_feed_and_logs_one_error(Action<CannedAccount> fault)
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m).Credit("2", 2m);
        await Run(database.Channels, backend, feedId);
        var before = await FeedById(database.Channels, feedId);
        canned.Credit("3", 3m);
        fault(canned);
        var log = new ListLogger<IntakeRun>();

        Assert.That(await Run(database.Channels, backend, feedId, log), Is.EqualTo(RunEnd.Fault));

        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(2));
        var after = await FeedById(database.Channels, feedId);
        Assert.That(after.IntakePosition, Is.EqualTo(before.IntakePosition));
        Assert.That(after.StoppedSince, Is.Null);
        Assert.That(await Checks(database.Channels, feedId), Has.Count.EqualTo(1));
        Assert.That(log.At(LogLevel.Error), Has.Count.EqualTo(1));
    }

    private static IEnumerable<TestCaseData> Stops()
    {
        yield return new TestCaseData(new Func<CannedAccount, CancellationTokenSource, TimeProvider?>((canned, stop) =>
            {
                canned.Before = token =>
                {
                    stop.Cancel();
                    token.ThrowIfCancellationRequested();
                    return Task.CompletedTask;
                };
                return null;
            }), 0)
            .SetName("Before the port has answered");
        yield return new TestCaseData(new Func<CannedAccount, CancellationTokenSource, TimeProvider?>((canned, stop) =>
            {
                canned.Override = _ =>
                {
                    stop.Cancel();
                    return null;
                };
                return null;
            }), 0)
            .SetName("After the port's answer and before the page's transaction");
        yield return new TestCaseData(new Func<CannedAccount, CancellationTokenSource, TimeProvider?>((_, stop) => new CancellingTime(stop)), 0)
            .SetName("Inside the transaction of a page");
        yield return new TestCaseData(new Func<CannedAccount, CancellationTokenSource, TimeProvider?>((canned, stop) =>
            {
                canned.Before = token =>
                {
                    if (canned.Calls == 2)
                    {
                        stop.Cancel();
                        token.ThrowIfCancellationRequested();
                    }

                    return Task.CompletedTask;
                };
                return null;
            }), 2)
            .SetName("After a page that was not the last");
    }

    [TestCaseSource(nameof(Stops))]
    public async Task A_run_stopped_at_a_step_leaves_what_the_table_says_and_the_next_run_ends_as_one_never_stopped(
        Func<CannedAccount, CancellationTokenSource, TimeProvider?> stopAt, int kept)
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m).Credit("2", 2m).Credit("3", 3m).Credit("4", 4m);
        canned.PageSize = 2;
        using var stop = new CancellationTokenSource();
        var time = stopAt(canned, stop) ?? new FakeTimeProvider(Now);

        Assert.That(() => Run(database.Channels, backend, feedId, time: time, cancellationToken: stop.Token), Throws.InstanceOf<OperationCanceledException>());

        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(kept));
        var stopped = await FeedById(database.Channels, feedId);
        Assert.That(stopped.IntakePosition, Is.EqualTo(kept == 0 ? null : $"after:{kept}"));
        Assert.That(stopped.ServingLimit, Is.Zero);
        Assert.That(await Checks(database.Channels, feedId), Is.Empty);
        await Invariants.Hold(database.Channels, feedId);

        canned.Before = null;
        canned.Override = null;
        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Done));
        var feed = await FeedById(database.Channels, feedId);
        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(4));
        Assert.That(feed.LastStatementBalance, Is.EqualTo(Money.Of(10m, Nzd)));
        Assert.That(feed.ServingLimit, Is.EqualTo(4));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task After_the_last_page_the_next_run_finds_nothing_new_and_checks_again()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m);
        await Run(database.Channels, backend, feedId);

        await Run(database.Channels, backend, feedId);

        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(1));
        Assert.That(await Checks(database.Channels, feedId), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task While_a_run_waits_inside_the_backend_a_second_run_of_the_feed_ends_at_once_and_another_feed_runs_to_its_end()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var (otherAccount, otherFeed) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Before = token => gate.Task.WaitAsync(TimeSpan.FromSeconds(20), token);
        backend.Account(otherAccount).Credit("1", 1m);

        var first = Run(database.Channels, backend, feedId);
        await Until(() => canned.Calls == 1);

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Busy));
        Assert.That(canned.Calls, Is.EqualTo(1));
        Assert.That(await Run(database.Channels, backend, otherFeed), Is.EqualTo(RunEnd.Done));

        gate.SetResult();
        Assert.That(await first, Is.EqualTo(RunEnd.Done));
        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task The_lock_of_a_run_ends_with_its_connection()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m);
        var unpooled = new SqlConnectionStringBuilder(database.Channels) { Pooling = false }.ConnectionString;
        var connection = new SqlConnection(unpooled);
        await connection.OpenAsync();
        await using (var command = new SqlCommand("EXEC sp_getapplock @Resource = @name, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0", connection))
        {
            command.Parameters.AddWithValue("@name", IntakeRun.LockName(feedId));
            await command.ExecuteNonQueryAsync();
        }

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Busy));

        // The client has let go when this returns. SQL Server ends the session, and the lock with it, a moment later.
        await connection.DisposeAsync();
        var end = await Run(database.Channels, backend, feedId);
        for (var waited = 0; end == RunEnd.Busy && waited < 500; waited++)
        {
            await Task.Delay(20);
            end = await Run(database.Channels, backend, feedId);
        }

        Assert.That(end, Is.EqualTo(RunEnd.Done));
    }

    [Test]
    public async Task No_transaction_is_open_while_the_backend_is_asked()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m).Credit("2", 2m);
        canned.PageSize = 1;
        canned.Before = async token =>
        {
            await using var connection = new SqlConnection(database.Channels);
            await connection.OpenAsync(token);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(token);
            await using var command = new SqlCommand($"SET LOCK_TIMEOUT 1000; SELECT FeedId FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = {feedId}", connection, transaction);
            await command.ExecuteScalarAsync(token);
        };

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Done));
        Assert.That(canned.Calls, Is.EqualTo(2));
    }

    internal static Task<RunEnd> Run(
        string connectionString, CannedBackend backend, int feedId, ILogger<IntakeRun>? log = null, TimeProvider? time = null, CancellationToken cancellationToken = default, FeedAlerts? alerts = null, BusinessDate? businessDate = null) =>
        new IntakeRun(Contexts(connectionString), backend, new NoBookings(), time ?? new FakeTimeProvider(Now), log ?? new ListLogger<IntakeRun>(), alerts ?? Alerts.Quiet())
            .Run(feedId, businessDate, cancellationToken);

    private static async Task AssertUnchanged(string connectionString, int feedId)
    {
        Assert.That(await Entries(connectionString, feedId), Is.Empty);
        Assert.That(await Checks(connectionString, feedId), Is.Empty);
        var feed = await FeedById(connectionString, feedId);
        Assert.That(feed.IntakePosition, Is.Null);
        Assert.That(feed.StoppedSince, Is.Null);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var waited = 0; !condition(); waited++)
        {
            if (waited > 500)
            {
                Assert.Fail("The condition did not come about in 10 seconds.");
            }

            await Task.Delay(20);
        }
    }

    /// <summary>A time that asks the run to stop when it is read: the run reads it inside the transaction of a page.</summary>
    private sealed class CancellingTime(CancellationTokenSource stop) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            stop.Cancel();
            return Now;
        }
    }
}
