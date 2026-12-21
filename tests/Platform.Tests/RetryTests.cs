using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Platform.Tests;

/// <summary>CH2 R9: a use case that lost a deadlock or a lock is run again from its start, at most three times.</summary>
public class RetryTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task A_use_case_that_succeeds_is_run_once()
    {
        var database = await TestRun.SharedDatabase();
        var runs = 0;

        var outcome = await Contexts(database.Channels).Run((_, _) => Task.FromResult(++runs), CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.Done(1)));
        Assert.That(runs, Is.EqualTo(1));
    }

    [Test]
    public async Task Of_two_use_cases_that_deadlock_both_end_well_and_one_was_run_twice()
    {
        var database = await TestRun.SharedDatabase();
        var first = await Store.RawFeed(database.Channels, Store.Account());
        var second = await Store.RawFeed(database.Channels, Store.Account());
        // The deadlock monitor finds the deadlock before a lock time-out this long.
        var contexts = Contexts(database.Channels, TimeSpan.FromSeconds(30));
        using var bothHold = new Barrier(2);
        int runsOfA = 0, runsOfB = 0;

        async Task<int> Lock(StoreContext context, int one, int other, Func<int> count, CancellationToken token)
        {
            var run = count();
            await LockFeed(context, one, token);
            if (run == 1)
            {
                await Task.Run(() => bothHold.SignalAndWait(TimeSpan.FromSeconds(30)), token);
            }

            await LockFeed(context, other, token);
            return run;
        }

        var a = contexts.Run((context, token) => Lock(context, first, second, () => Interlocked.Increment(ref runsOfA), token), CancellationToken.None);
        var b = contexts.Run((context, token) => Lock(context, second, first, () => Interlocked.Increment(ref runsOfB), token), CancellationToken.None);
        var outcomes = await Task.WhenAll(a, b);

        Assert.That(outcomes, Has.All.InstanceOf<UseCaseOutcome<int>.Done>());
        Assert.That(new[] { runsOfA, runsOfB }.Order(), Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public async Task A_use_case_whose_lock_is_never_granted_is_run_three_times_and_gives_try_again_later()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Store.RawFeed(database.Channels, Store.Account());
        await using var hold = await Hold(database.Channels, feed);
        var runs = 0;

        var outcome = await Contexts(database.Channels, TimeSpan.FromMilliseconds(200)).Run(
            async (context, token) =>
            {
                runs++;
                await LockFeed(context, feed, token);
                await context.Database.ExecuteSqlAsync($"UPDATE channels.Feed SET StartedBy = N'changed' WHERE FeedId = {feed}", token);
                return runs;
            },
            CancellationToken.None);
        await hold.DisposeAsync();

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.TryAgainLater()));
        Assert.That(runs, Is.EqualTo(3));
        Assert.That(await Store.Scalar(database.Channels, $"SELECT StartedBy FROM channels.Feed WHERE FeedId = {feed}"), Is.EqualTo("local"));
    }

    [Test]
    public async Task A_use_case_whose_lock_is_let_go_after_its_first_run_ends_well_on_its_second()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Store.RawFeed(database.Channels, Store.Account());
        var hold = await Hold(database.Channels, feed);
        var runs = 0;

        var outcome = await Contexts(database.Channels, TimeSpan.FromMilliseconds(200)).Run(
            async (context, token) =>
            {
                if (++runs == 2)
                {
                    await hold.DisposeAsync();
                }

                await LockFeed(context, feed, token);
                return runs;
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.Done(2)));
    }

    [Test]
    public async Task A_use_case_that_throws_an_exception_of_its_own_is_run_once_and_the_caller_gets_it()
    {
        var database = await TestRun.SharedDatabase();
        var runs = 0;

        Assert.That(
            () => Contexts(database.Channels).Run<int>((_, _) => { runs++; throw new FormatException("its own"); }, CancellationToken.None),
            Throws.InstanceOf<FormatException>().With.Message.EqualTo("its own"));
        Assert.That(runs, Is.EqualTo(1));
    }

    [Test]
    public async Task A_use_case_that_wrote_and_then_failed_and_then_succeeded_left_one_row()
    {
        var database = await TestRun.SharedDatabase();
        var held = await Store.RawFeed(database.Channels, Store.Account());
        var hold = await Hold(database.Channels, held);
        var account = Store.Account();
        var runs = 0;

        var outcome = await Contexts(database.Channels, TimeSpan.FromMilliseconds(200)).Run(
            async (context, token) =>
            {
                context.Feeds.Add(new FeedRow { AccountNumber = account, Currency = Nzd, StartedAt = DateTimeOffset.UnixEpoch, LastStatementBalance = Money.Zero(Nzd) });
                await context.SaveChangesAsync(token);
                if (++runs == 2)
                {
                    await hold.DisposeAsync();
                }

                await LockFeed(context, held, token);
                return runs;
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.Done(2)));
        Assert.That(await Store.Scalar(database.Channels, "SELECT COUNT(*) FROM channels.Feed WHERE AccountNumber = @a", new SqlParameter("@a", account)), Is.EqualTo(1));
    }

    private static ModuleContexts<StoreContext> Contexts(string connectionString, TimeSpan? lockTimeout = null) =>
        new(connectionString, options => new StoreContext(options), lockTimeout);

    private static Task LockFeed(StoreContext context, int feed, CancellationToken token) =>
        context.Database.ExecuteSqlAsync($"SELECT FeedId FROM channels.Feed WITH (UPDLOCK, ROWLOCK) WHERE FeedId = {feed}", token);

    /// <summary>A transaction of the test that holds an update lock on the feed until it is disposed.</summary>
    private static async Task<HeldLock> Hold(string connectionString, int feed)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand($"SELECT FeedId FROM channels.Feed WITH (UPDLOCK, ROWLOCK) WHERE FeedId = {feed}", connection, transaction);
        await command.ExecuteScalarAsync();
        return new HeldLock(connection, transaction);
    }

    private sealed class HeldLock(SqlConnection connection, SqlTransaction transaction) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
            {
                return;
            }

            await transaction.RollbackAsync();
            await connection.DisposeAsync();
        }
    }
}

/// <summary>CH2 R6, R9 and R33: the contexts of a module on a connection that a caller holds.</summary>
public class HeldConnectionTests
{
    [Test]
    public async Task A_connection_the_module_opens_has_the_lock_time_out()
    {
        var database = await TestRun.SharedDatabase();
        var contexts = new ModuleContexts<StoreContext>(database.Channels, options => new StoreContext(options), TimeSpan.FromMilliseconds(300));

        await using var connection = await contexts.OpenConnection(CancellationToken.None);
        await using var command = new SqlCommand("SELECT @@LOCK_TIMEOUT", connection);

        Assert.That(await command.ExecuteScalarAsync(), Is.EqualTo(300));
    }

    [Test]
    public async Task Every_context_and_every_use_case_on_a_held_connection_is_made_on_it()
    {
        var database = await TestRun.SharedDatabase();
        var contexts = new ModuleContexts<StoreContext>(database.Channels, options => new StoreContext(options));
        await using var connection = await contexts.OpenConnection(CancellationToken.None);
        await using var command = new SqlCommand("SELECT @@SPID", connection);
        var session = (short)(await command.ExecuteScalarAsync())!;
        var held = contexts.On(connection);

        await using (var context = held.Create())
        {
            Assert.That((await context.Database.SqlQueryRaw<short>("SELECT @@SPID AS Value").ToListAsync()).Single(), Is.EqualTo(session));
        }

        var outcome = await held.Run(async (context, token) => (await context.Database.SqlQueryRaw<short>("SELECT @@SPID AS Value").ToListAsync(token)).Single(), CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<short>.Done(session)));
        Assert.That(connection.State, Is.EqualTo(System.Data.ConnectionState.Open));
    }
}
