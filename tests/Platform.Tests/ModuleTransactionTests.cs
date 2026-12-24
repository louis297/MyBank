using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Platform.Tests;

/// <summary>CL1 R3: one connection and one transaction that the contexts of several projects of a module join.</summary>
public class ModuleTransactionTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task What_one_context_wrote_the_next_reads_and_a_context_outside_does_not()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();

        var outcome = await new ModuleTransactions(database.Channels).Run(
            async (transaction, token) =>
            {
                await using var first = transaction.Context<StoreContext>(options => new(options));
                await Write(first, account, token);
                await using var second = transaction.Context<OtherContext>(options => new(options));
                await using var outside = Store.Context(database.Channels);
                return (Inside: await second.Feeds.CountAsync(row => row.AccountNumber == account, token), Outside: await outside.Feeds.CountAsync(row => row.AccountNumber == account, token));
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<(int, int)>.Done((1, 0))));
    }

    [Test]
    public async Task Its_contexts_are_in_one_session_and_one_transaction()
    {
        var database = await TestRun.SharedDatabase();

        var outcome = await new ModuleTransactions(database.Channels).Run(
            async (transaction, token) =>
            {
                await using var first = transaction.Context<StoreContext>(options => new(options));
                await using var second = transaction.Context<OtherContext>(options => new(options));
                return (First: await Where(first, token), Second: await Where(second, token));
            },
            CancellationToken.None);

        var (one, other) = ((UseCaseOutcome<(string First, string Second)>.Done)outcome).Value;
        Assert.That(other, Is.EqualTo(one));
        Assert.That(one, Does.Not.EndWith("/"), "there is a transaction");
    }

    [Test]
    public async Task When_the_function_ends_what_both_contexts_wrote_is_there()
    {
        var database = await TestRun.SharedDatabase();
        string[] accounts = [Store.Account(), Store.Account()];

        var outcome = await new ModuleTransactions(database.Channels).Run((transaction, token) => WriteBoth(transaction, accounts, token), CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<bool>.Done(true)));
        Assert.That(await InStore(database, accounts), Is.EqualTo(2));
    }

    [Test]
    public async Task When_the_function_throws_after_both_writes_neither_is_there_and_the_caller_gets_the_exception()
    {
        var database = await TestRun.SharedDatabase();
        string[] accounts = [Store.Account(), Store.Account()];
        var runs = 0;

        Assert.That(
            () => new ModuleTransactions(database.Channels).Run<bool>(
                async (transaction, token) =>
                {
                    runs++;
                    await WriteBoth(transaction, accounts, token);
                    throw new FormatException("its own");
                },
                CancellationToken.None),
            Throws.InstanceOf<FormatException>().With.Message.EqualTo("its own"));

        Assert.That(runs, Is.EqualTo(1));
        Assert.That(await InStore(database, accounts), Is.Zero);
    }

    [Test]
    public async Task Disposing_a_context_leaves_the_transaction_open()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();

        var outcome = await new ModuleTransactions(database.Channels).Run(
            async (transaction, token) =>
            {
                await using (var first = transaction.Context<StoreContext>(options => new(options)))
                {
                    await Write(first, account, token);
                }

                await using var third = transaction.Context<StoreContext>(options => new(options));
                await using var outside = Store.Context(database.Channels);
                return (Inside: await third.Feeds.CountAsync(row => row.AccountNumber == account, token), Outside: await outside.Feeds.CountAsync(row => row.AccountNumber == account, token));
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<(int, int)>.Done((1, 0))));
        Assert.That(await InStore(database, account), Is.EqualTo(1));
    }

    /// <summary>The deadlock is made with two locks of the test's own. The run that lost it wrote a row before, which did not stay.</summary>
    [Test]
    public async Task A_function_that_lost_a_deadlock_is_run_again_in_a_fresh_transaction_and_left_its_rows_once()
    {
        var database = await TestRun.SharedDatabase();
        var transactions = new ModuleTransactions(database.Channels, TimeSpan.FromSeconds(30));
        var name = $"{Guid.NewGuid():N}";
        using var bothHold = new Barrier(2);

        async Task<(int Runs, int Transactions)> Both(string account, string one, string other)
        {
            var seen = new List<ModuleTransaction>();
            var outcome = await transactions.Run(
                async (transaction, token) =>
                {
                    seen.Add(transaction);
                    await using var context = transaction.Context<StoreContext>(options => new(options));
                    await Write(context, account, token);
                    await transaction.Lock(one, TransactionLockMode.Exclusive, token);
                    if (seen.Count == 1)
                    {
                        await Task.Run(() => bothHold.SignalAndWait(TimeSpan.FromSeconds(30)), token);
                    }

                    await transaction.Lock(other, TransactionLockMode.Exclusive, token);
                    return true;
                },
                CancellationToken.None);
            Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<bool>.Done(true)));
            return (seen.Count, seen.Distinct().Count());
        }

        string[] accounts = [Store.Account(), Store.Account()];
        var runs = await Task.WhenAll(Both(accounts[0], name + "-a", name + "-b"), Both(accounts[1], name + "-b", name + "-a"));

        Assert.That(runs.Order(), Is.EqualTo(new[] { (1, 1), (2, 2) }));
        Assert.That((await InStore(database, accounts[0]), await InStore(database, accounts[1])), Is.EqualTo((1, 1)));
    }

    [Test]
    public async Task A_lock_that_is_never_granted_gives_try_again_later_after_three_runs()
    {
        var database = await TestRun.SharedDatabase();
        var name = $"{Guid.NewGuid():N}";
        await using var connection = new SqlConnection(database.Channels);
        await connection.OpenAsync();
        await using var held = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var take = new SqlCommand("EXEC sp_getapplock @Resource = @name, @LockMode = N'Exclusive', @LockOwner = N'Transaction';", connection, held);
        take.Parameters.AddWithValue("@name", name);
        await take.ExecuteNonQueryAsync();
        var runs = 0;

        var outcome = await new ModuleTransactions(database.Channels, TimeSpan.FromMilliseconds(200)).Run(
            async (transaction, token) =>
            {
                runs++;
                await transaction.Lock(name, TransactionLockMode.Shared, token);
                return runs;
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.TryAgainLater()));
        Assert.That(runs, Is.EqualTo(3));
    }

    [TestCase(null, 5000)]
    [TestCase(300, 300)]
    public async Task Its_connection_has_the_lock_time_out(int? given, int expected)
    {
        var database = await TestRun.SharedDatabase();

        var outcome = await new ModuleTransactions(database.Channels, given is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : null).Run(
            async (transaction, token) =>
            {
                await using var context = transaction.Context<StoreContext>(options => new(options));
                return (await context.Database.SqlQueryRaw<int>("SELECT @@LOCK_TIMEOUT AS Value").ToListAsync(token)).Single();
            },
            CancellationToken.None);

        Assert.That(outcome, Is.EqualTo(new UseCaseOutcome<int>.Done(expected)));
    }

    private static async Task<bool> WriteBoth(ModuleTransaction transaction, string[] accounts, CancellationToken token)
    {
        await using var first = transaction.Context<StoreContext>(options => new(options));
        await using var second = transaction.Context<OtherContext>(options => new(options));
        await Write(first, accounts[0], token);
        second.Feeds.Add(Feed(accounts[1]));
        await second.SaveChangesAsync(token);
        return true;
    }

    private static async Task Write(StoreContext context, string account, CancellationToken token)
    {
        context.Feeds.Add(Feed(account));
        await context.SaveChangesAsync(token);
    }

    private static FeedRow Feed(string account) =>
        new() { AccountNumber = account, Currency = Nzd, StartedAt = DateTimeOffset.UnixEpoch, LastStatementBalance = Money.Zero(Nzd) };

    private static async Task<string> Where(DbContext context, CancellationToken token) =>
        (await context.Database.SqlQueryRaw<string>("SELECT CONCAT(@@SPID, '/', IIF(@@TRANCOUNT = 1, CURRENT_TRANSACTION_ID(), NULL)) AS Value").ToListAsync(token)).Single();

    private static async Task<int> InStore(TestDatabase database, params string[] accounts)
    {
        await using var context = Store.Context(database.Channels);
        return await context.Feeds.CountAsync(row => accounts.Contains(row.AccountNumber));
    }
}
