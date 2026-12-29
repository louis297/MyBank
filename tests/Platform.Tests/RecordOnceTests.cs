using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Platform.Tests;

/// <summary>
/// CL3 R1: a use case that reads the record it is about to write is run once more when a unique key refused what it wrote. The key of
/// these tests is the one that keeps one feed for an account number.
/// </summary>
public class RecordOnceTests
{
    private const int UniqueConstraintBroken = 2627;
    private const int UniqueIndexBroken = 2601;

    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(30);
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task Of_two_at_once_one_writes_and_the_other_is_run_once_more_and_reads_what_the_first_wrote()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();
        using var bothHaveRead = new Barrier(2);

        async Task<(bool Wrote, int Runs, int Transactions)> Keep()
        {
            var seen = new List<ModuleTransaction>();
            var outcome = await Transactions(database).RecordOnce(
                async (transaction, token) =>
                {
                    seen.Add(transaction);
                    await using var context = transaction.Context<StoreContext>(options => new(options));
                    var isThere = await context.Feeds.AnyAsync(row => row.AccountNumber == account, token);
                    if (seen.Count == 1)
                    {
                        await Task.Run(() => bothHaveRead.SignalAndWait(Soon), token);
                    }

                    return !isThere && await Write(context, account, token);
                },
                CancellationToken.None);
            return (((UseCaseOutcome<bool>.Done)outcome).Value, seen.Count, seen.Distinct().Count());
        }

        var both = await Task.WhenAll(Keep(), Keep());

        Assert.That(both, Is.EquivalentTo(new[] { (true, 1, 1), (false, 2, 2) }));
        Assert.That(await InStore(database, account), Is.EqualTo(1));
    }

    [Test]
    public async Task Nothing_of_the_run_that_lost_the_key_stays()
    {
        var database = await TestRun.SharedDatabase();
        var (taken, before) = (Store.Account(), Store.Account());
        await Store.RawFeed(database.Channels, taken);
        var runs = 0;

        var outcome = await Transactions(database).RecordOnce(
            async (transaction, token) =>
            {
                if (++runs == 1)
                {
                    await using var context = transaction.Context<StoreContext>(options => new(options));
                    await Write(context, before, token);
                    await Write(context, taken, token);
                }

                return runs;
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.Done(2)));
        Assert.That(await InStore(database, before), Is.Zero);
    }

    [Test]
    public async Task A_key_that_is_lost_in_the_second_run_too_reaches_the_caller()
    {
        var database = await TestRun.SharedDatabase();
        var taken = Store.Account();
        await Store.RawFeed(database.Channels, taken);
        var runs = 0;

        var error = await Assert.CatchAsync<DbUpdateException>(() => Transactions(database).RecordOnce(
            async (transaction, token) =>
            {
                runs++;
                await using var context = transaction.Context<StoreContext>(options => new(options));
                return await Write(context, taken, token);
            },
            CancellationToken.None));

        Assert.That((error?.InnerException as SqlException)?.Number, Is.EqualTo(UniqueConstraintBroken));
        Assert.That(runs, Is.EqualTo(2));
    }

    [TestCase(3)]
    [TestCase(4)]
    public async Task One_that_may_be_run_more_often_is_run_until_it_writes_a_key_that_is_free(int runsAtMost)
    {
        var database = await TestRun.SharedDatabase();
        var (taken, free) = (Store.Account(), Store.Account());
        await Store.RawFeed(database.Channels, taken);
        var runs = 0;

        await Assert.ThatAsync(
            () => Transactions(database).RecordOnce(
                async (transaction, token) =>
                {
                    await using var context = transaction.Context<StoreContext>(options => new(options));
                    return await Write(context, ++runs < 3 ? taken : free, token);
                },
                runsAtMost,
                CancellationToken.None),
            Throws.Nothing);

        Assert.That(runs, Is.EqualTo(3));
        Assert.That(await InStore(database, free), Is.EqualTo(1));
    }

    [Test]
    public async Task A_key_that_is_lost_in_the_last_of_its_runs_reaches_the_caller()
    {
        var database = await TestRun.SharedDatabase();
        var taken = Store.Account();
        await Store.RawFeed(database.Channels, taken);
        var runs = 0;

        await Assert.CatchAsync<DbUpdateException>(() => Transactions(database).RecordOnce(
            async (transaction, token) =>
            {
                runs++;
                await using var context = transaction.Context<StoreContext>(options => new(options));
                return await Write(context, taken, token);
            },
            runs: 4,
            CancellationToken.None));

        Assert.That(runs, Is.EqualTo(4));
    }

    /// <summary>A unique index has an error of its own, and a statement that is no save of a context gives it as it is.</summary>
    [Test]
    public async Task A_unique_index_that_refuses_a_row_is_a_key_that_was_lost()
    {
        var database = await TestRun.SharedDatabase();
        var runs = 0;

        var error = await Assert.CatchAsync<SqlException>(() => Transactions(database).RecordOnce(
            async (transaction, token) =>
            {
                runs++;
                await using var context = transaction.Context<StoreContext>(options => new(options));
                return await context.Database.ExecuteSqlRawAsync(
                    "CREATE TABLE #Kept (Id int NOT NULL); CREATE UNIQUE INDEX IX_Kept_Id ON #Kept (Id); INSERT INTO #Kept (Id) VALUES (1), (1);", token);
            },
            CancellationToken.None));

        Assert.That(error?.Number, Is.EqualTo(UniqueIndexBroken));
        Assert.That(runs, Is.EqualTo(2));
    }

    /// <summary>The second run has the three tries of CL1 R3 for itself: it is the victim of a deadlock, and is run again.</summary>
    [Test]
    public async Task A_second_run_that_loses_a_deadlock_is_run_again()
    {
        var database = await TestRun.SharedDatabase();
        var taken = Store.Account();
        await Store.RawFeed(database.Channels, taken);
        var (one, other) = ($"{Guid.NewGuid():N}", $"{Guid.NewGuid():N}");
        var otherIsHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var oneIsHeld = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rival = new ModuleTransactions(database.Channels, Soon).Run(
            async (transaction, token) =>
            {
                await transaction.Lock(other, TransactionLockMode.Exclusive, token);
                otherIsHeld.TrySetResult();
                await oneIsHeld.Task.WaitAsync(Soon, token);
                await transaction.Lock(one, TransactionLockMode.Exclusive, token);
                return true;
            },
            CancellationToken.None);
        await otherIsHeld.Task.WaitAsync(Soon);
        var runs = 0;

        var outcome = await new ModuleTransactions(database.Channels, Soon).RecordOnce(
            async (transaction, token) =>
            {
                runs++;
                await using var context = transaction.Context<StoreContext>(options => new(options));
                if (runs == 1)
                {
                    await Write(context, taken, token);
                }

                if (runs == 2)
                {
                    await context.Database.ExecuteSqlRawAsync("SET DEADLOCK_PRIORITY LOW;", token);
                    await transaction.Lock(one, TransactionLockMode.Exclusive, token);
                    oneIsHeld.TrySetResult();
                    await transaction.Lock(other, TransactionLockMode.Exclusive, token);
                }

                return runs;
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.Done(3)));
        Assert.That(await rival, Is.EqualTo(new UseCaseOutcome<bool>.Done(true)));
    }

    [Test]
    public async Task In_the_way_of_run_a_use_case_that_loses_a_key_is_run_once()
    {
        var database = await TestRun.SharedDatabase();
        var taken = Store.Account();
        await Store.RawFeed(database.Channels, taken);
        var runs = 0;

        await Assert.CatchAsync<DbUpdateException>(() => Transactions(database).Run(
            async (transaction, token) =>
            {
                runs++;
                await using var context = transaction.Context<StoreContext>(options => new(options));
                return await Write(context, taken, token);
            },
            CancellationToken.None));

        Assert.That(runs, Is.EqualTo(1));
    }

    private static ModuleTransactions Transactions(TestDatabase database) => new(database.Channels);

    private static async Task<bool> Write(StoreContext context, string account, CancellationToken token)
    {
        context.Feeds.Add(new() { AccountNumber = account, Currency = Nzd, StartedAt = DateTimeOffset.UnixEpoch, LastStatementBalance = Money.Zero(Nzd) });
        await context.SaveChangesAsync(token);
        return true;
    }

    private static async Task<int> InStore(TestDatabase database, string account)
    {
        await using var context = Store.Context(database.Channels);
        return await context.Feeds.CountAsync(row => row.AccountNumber == account);
    }
}
