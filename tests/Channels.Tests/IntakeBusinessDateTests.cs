using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH8 R12 and R13: a tick of intake asks for the backend's business date once, first, and each check keeps it.</summary>
public class IntakeBusinessDateTests
{
    private static readonly BusinessDate Eighth = BusinessDate.Of(2026, 12, 8);

    [Test]
    public async Task A_tick_asks_for_the_business_date_once_before_any_read_of_activity()
    {
        await using var database = await TestRun.FreshDatabase();
        var (backend, _) = await ThreeFeeds(database.Channels);
        var readsBefore = new List<int>();
        backend.BusinessDateBefore = _ =>
        {
            readsBefore.Add(backend.Calls());
            return Task.CompletedTask;
        };

        await using var host = await WorkerHost.Start(database.Channels, backend, interval: "00:00:05");
        await host.WaitForTicks(1);
        Assert.That((backend.BusinessDateCalls, backend.Calls()), Is.EqualTo((1, 3)));

        host.Time.Advance(TimeSpan.FromSeconds(5));
        await host.WaitForTicks(2);

        Assert.That((backend.BusinessDateCalls, backend.Calls()), Is.EqualTo((2, 6)));
        Assert.That(readsBefore, Is.EqualTo(new[] { 0, 3 }));
    }

    [Test]
    public async Task Every_check_of_the_tick_keeps_the_date_the_one_that_did_not_agree_too()
    {
        await using var database = await TestRun.FreshDatabase();
        var (backend, feeds) = await ThreeFeeds(database.Channels);
        var differs = backend.Account((await FeedById(database.Channels, feeds[1])).AccountNumber);
        differs.Balance = Money.Of(9m, differs.Currency);

        await using var host = await WorkerHost.Start(database.Channels, backend);
        await host.WaitForTicks(1);

        Assert.That((await FeedById(database.Channels, feeds[1])).StopReason, Is.EqualTo("balanceDiffers"));
        foreach (var feed in feeds)
        {
            Assert.That((await Checks(database.Channels, feed)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { Eighth }));
        }
    }

    [TestCase(false, LogLevel.Warning)]
    [TestCase(true, LogLevel.Error)]
    public async Task With_no_date_from_the_backend_the_tick_says_so_once_and_its_runs_take_in_and_check_as_before(bool throws, LogLevel level)
    {
        await using var database = await TestRun.FreshDatabase();
        var (backend, feeds) = await ThreeFeeds(database.Channels);
        if (throws)
        {
            backend.BusinessDateBefore = _ => throw new InvalidOperationException("The made-up fault 41c9.");
        }
        else
        {
            backend.BusinessDateUnreachable = "no answer in time";
        }

        await using var host = await WorkerHost.Start(database.Channels, backend);
        await host.WaitForTicks(1);

        var said = host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Warning).ToList();
        Assert.That(said.Select(entry => entry.Level), Is.EqualTo(new[] { level }));
        Assert.That(said[0].Message, Does.Contain("business date"));
        foreach (var feedId in feeds)
        {
            var feed = await FeedById(database.Channels, feedId);
            Assert.That((feed.ServingLimit, feed.StopReason, feed.NextStatementDate), Is.EqualTo((1L, (string?)null, (BusinessDate?)null)));
            Assert.That((await Checks(database.Channels, feedId)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { null }));
        }
    }

    [Test]
    public async Task A_host_asked_to_stop_while_the_business_date_is_asked_for_stops_and_no_run_has_begun()
    {
        await using var database = await TestRun.FreshDatabase();
        var (backend, _) = await ThreeFeeds(database.Channels);
        backend.BusinessDateBefore = token => Task.Delay(Timeout.Infinite, token);
        var host = await WorkerHost.Start(database.Channels, backend);
        await host.Until(() => backend.BusinessDateCalls == 1);

        await host.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20));

        Assert.That(backend.Calls(), Is.Zero);
        Assert.That(host.Logs.Entries.Where(entry => entry.Level >= LogLevel.Warning), Is.Empty);
    }

    [Test]
    public async Task A_run_that_is_given_a_date_writes_it_with_its_check()
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (account, feedId) = await StartedFeed(store);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m);

        await IntakeRunTests.Run(store, backend, feedId, businessDate: Eighth);

        Assert.That((await Checks(store, feedId)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { Eighth }));
        Assert.That(backend.BusinessDateCalls, Is.Zero, "a run does not ask for a date itself");
    }

    [TestCase(null)]
    [TestCase("2026-12-08")]
    public async Task A_run_that_is_given_no_date_writes_none_and_leaves_the_next_statement_date(string? next)
    {
        var store = (await TestRun.SharedDatabase()).Channels;
        var (account, feedId) = await StartedFeed(store);
        await using (var connection = new SqlConnection(store))
        {
            await connection.OpenAsync();
            await using var command = new SqlCommand("UPDATE channels.Feed SET NextStatementDate = @next WHERE FeedId = @feed", connection);
            command.Parameters.AddWithValue("@next", next is null ? DBNull.Value : next);
            command.Parameters.AddWithValue("@feed", feedId);
            await command.ExecuteNonQueryAsync();
        }

        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m);

        await IntakeRunTests.Run(store, backend, feedId);

        Assert.That((await Checks(store, feedId)).Select(check => check.BusinessDate), Is.EqualTo(new BusinessDate?[] { null }));
        Assert.That((await FeedById(store, feedId)).NextStatementDate?.ToString(), Is.EqualTo(next));
    }

    /// <summary>A backend at 2026-12-08, and three feeds with one credit each.</summary>
    private static async Task<(CannedBackend Backend, IReadOnlyList<int> Feeds)> ThreeFeeds(string store)
    {
        var backend = new CannedBackend { BusinessDate = Eighth };
        var feeds = new List<int>();
        for (var n = 0; n < 3; n++)
        {
            var (account, feedId) = await StartedFeed(store);
            backend.Account(account).Credit("1", 1m);
            feeds.Add(feedId);
        }

        return (backend, feeds);
    }
}
