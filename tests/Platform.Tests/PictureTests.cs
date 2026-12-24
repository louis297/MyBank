using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MyBank.Platform.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Platform.Tests;

/// <summary>CL7 R1: a read over the tables of several projects of a module, as they were at one moment.</summary>
public class PictureTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task Every_read_of_a_picture_is_of_the_moment_of_the_first()
    {
        var database = await TestRun.SharedDatabase();
        var (there, later) = (Store.Account(), Store.Account());
        var feed = await Store.RawFeed(database.Channels, there);
        string[] accounts = [there, later];

        async Task<(int Feeds, int Entries)> Read(ModuleTransaction transaction, CancellationToken token)
        {
            await using var second = transaction.Context<StoreContext>(options => new(options));
            var entries = await second.Entries.CountAsync(row => row.FeedId == feed, token);
            await using var first = transaction.Context<OtherContext>(options => new(options));
            return (await first.Feeds.CountAsync(row => accounts.Contains(row.AccountNumber), token), entries);
        }

        var transactions = new ModuleTransactions(database.Channels);
        var during = await transactions.Picture(
            async (transaction, token) =>
            {
                await using var first = transaction.Context<OtherContext>(options => new(options));
                Assert.That(await first.Feeds.CountAsync(row => accounts.Contains(row.AccountNumber), token), Is.EqualTo(1));
                await using (var outside = Store.Context(database.Channels))
                {
                    outside.Feeds.Add(Feed(later));
                    outside.Entries.Add(Entry(feed));
                    await outside.SaveChangesAsync(token);
                }

                return await Read(transaction, token);
            },
            CancellationToken.None);

        Assert.That(during, Is.EqualTo((1, 0)));
        Assert.That(await transactions.Picture(Read, CancellationToken.None), Is.EqualTo((2, 1)));
    }

    [Test]
    public async Task Nothing_that_was_written_in_a_picture_stays()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();

        var written = await new ModuleTransactions(database.Channels).Picture(
            async (transaction, token) =>
            {
                await using var context = transaction.Context<StoreContext>(options => new(options));
                context.Feeds.Add(Feed(account));
                return await context.SaveChangesAsync(token);
            },
            CancellationToken.None);

        Assert.That(written, Is.EqualTo(1));
        Assert.That(await InStore(database, account), Is.Zero);
    }

    [Test]
    public async Task A_function_that_throws_is_run_once_and_its_caller_gets_the_exception()
    {
        var database = await TestRun.SharedDatabase();
        var account = Store.Account();
        var runs = 0;

        Assert.That(
            () => new ModuleTransactions(database.Channels).Picture<bool>(
                async (transaction, token) =>
                {
                    runs++;
                    await using var context = transaction.Context<StoreContext>(options => new(options));
                    context.Feeds.Add(Feed(account));
                    await context.SaveChangesAsync(token);
                    throw new FormatException("its own");
                },
                CancellationToken.None),
            Throws.InstanceOf<FormatException>().With.Message.EqualTo("its own"));

        Assert.That(runs, Is.EqualTo(1));
        Assert.That(await InStore(database, account), Is.Zero);
    }

    /// <summary>A use case that lost a lock is run again. A picture is not, and tells its caller what SQL Server said.</summary>
    [Test]
    public async Task A_lock_that_a_picture_asks_for_by_mistake_and_loses_reaches_its_caller()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Store.RawFeed(database.Channels, Store.Account());
        await using var held = await Held(database, feed);
        var runs = 0;

        Assert.That(
            () => new ModuleTransactions(database.Channels, TimeSpan.FromMilliseconds(200)).Picture(
                async (transaction, token) =>
                {
                    runs++;
                    await using var context = transaction.Context<StoreContext>(options => new(options));
                    return await context.Database.ExecuteSqlAsync($"UPDATE channels.Feed SET StartedBy = N'other' WHERE FeedId = {feed}", token);
                },
                CancellationToken.None),
            Throws.InstanceOf<SqlException>().With.Property(nameof(SqlException.Number)).EqualTo(1222));

        Assert.That(runs, Is.EqualTo(1));
    }

    [Test]
    public async Task A_picture_does_not_wait_for_a_row_that_another_transaction_holds()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await Store.RawFeed(database.Channels, Store.Account());
        await using var held = await Held(database, feed);

        var startedBy = await new ModuleTransactions(database.Channels, TimeSpan.FromMilliseconds(200)).Picture(
            async (transaction, token) =>
            {
                await using var context = transaction.Context<StoreContext>(options => new(options));
                return (await context.Feeds.AsNoTracking().SingleAsync(row => row.FeedId == feed, token)).StartedBy;
            },
            CancellationToken.None);

        Assert.That(startedBy, Is.EqualTo("local"));
    }

    /// <summary>A transaction of the test's own that has changed the row of a feed and has not ended. Closing the connection rolls it back.</summary>
    private static async Task<SqlConnection> Held(TestDatabase database, int feed)
    {
        var connection = new SqlConnection(database.Channels);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var change = new SqlCommand($"UPDATE channels.Feed SET StartedBy = N'held' WHERE FeedId = {feed}", connection, transaction);
        Assert.That(await change.ExecuteNonQueryAsync(), Is.EqualTo(1));
        return connection;
    }

    private static FeedRow Feed(string account) =>
        new() { AccountNumber = account, Currency = Nzd, StartedAt = DateTimeOffset.UnixEpoch, LastStatementBalance = Money.Zero(Nzd) };

    private static EntryRow Entry(int feed) => new()
    {
        FeedId = feed,
        SequenceNumber = 1,
        EntryId = Store.Hex(),
        Currency = Nzd,
        Amount = Money.Of(1m, Nzd),
        StatementBalance = Money.Of(1m, Nzd),
        BookingDate = BusinessDate.Of(2026, 12, 5),
        ValueDate = BusinessDate.Of(2026, 12, 5),
        SourceId = "1",
        AppendedAt = DateTimeOffset.UnixEpoch,
    };

    private static async Task<int> InStore(TestDatabase database, string account)
    {
        await using var context = Store.Context(database.Channels);
        return await context.Feeds.CountAsync(row => row.AccountNumber == account);
    }
}
