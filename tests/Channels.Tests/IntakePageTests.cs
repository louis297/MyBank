using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Payments;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R29 to R31, R35 and R36: a run takes a page in, against the database and the canned backend.</summary>
public class IntakePageTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task A_page_of_three_movements_is_appended_and_the_feed_holds_its_position_number_and_balance()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 100m).Debit("2", 30m).Credit("3", 5.50m);

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Done));

        var entries = await Entries(database.Channels, feedId);
        Assert.That(entries.Select(entry => entry.SequenceNumber), Is.EqualTo(new long[] { 1, 2, 3 }));
        Assert.That(entries.Select(entry => entry.StatementBalance), Is.EqualTo(new[] { Money.Of(100m, Nzd), Money.Of(70m, Nzd), Money.Of(75.50m, Nzd) }));
        Assert.That(entries.Select(entry => entry.Direction), Is.EqualTo(new[] { "credit", "debit", "credit" }));
        Assert.That(entries.Select(entry => entry.MadeFrom), Has.All.EqualTo("movement"));
        Assert.That(entries.Select(entry => entry.Kind), Has.All.EqualTo("ordinary"));
        Assert.That(entries.Select(entry => (entry.SourceBackend, entry.SourceId)), Is.EqualTo(new[] { ("canned", "1"), ("canned", "2"), ("canned", "3") }));
        Assert.That(entries.Select(entry => entry.ReturnOf), Has.All.Null);
        Assert.That(entries.Select(entry => entry.BookingDate), Has.All.EqualTo(CannedAccount.DefaultDate));
        Assert.That(entries.Select(entry => entry.AppendedAt), Has.All.EqualTo(Now));
        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.IntakePosition, Is.EqualTo("after:3"));
        Assert.That(feed.LastSequenceNumber, Is.EqualTo(3));
        Assert.That(feed.LastStatementBalance, Is.EqualTo(Money.Of(75.50m, Nzd)));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task A_second_page_continues_the_numbers_and_the_balance()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 100m).Debit("2", 30m).Credit("3", 5.50m);
        await Run(database.Channels, backend, feedId);
        backend.Account(account).Debit("4", 100m);

        await Run(database.Channels, backend, feedId);

        var entries = await Entries(database.Channels, feedId);
        Assert.That(entries[^1].SequenceNumber, Is.EqualTo(4));
        Assert.That(entries[^1].StatementBalance, Is.EqualTo(Money.Of(-24.50m, Nzd)));
        Assert.That((await FeedById(database.Channels, feedId)).IntakePosition, Is.EqualTo("after:4"));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public void An_entry_id_is_32_lower_case_hexadecimal_digits_and_a_thousand_are_a_thousand_different()
    {
        var ids = Enumerable.Range(0, 1000).Select(_ => EntryIds.New()).ToList();

        Assert.That(ids, Has.All.Match("^[0-9a-f]{32}$"));
        Assert.That(ids, Is.Unique);
    }

    [Test]
    public async Task A_page_whose_third_entry_breaks_a_key_appends_nothing_and_the_position_does_not_move()
    {
        var database = await TestRun.SharedDatabase();
        var (otherAccount, otherFeed) = await StartedFeed(database.Channels);
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(otherAccount).Credit("1", 1m);
        var taken = EntryIds.New();
        await Run(database.Channels, backend, otherFeed, () => taken);
        backend.Account(account).Credit("1", 1m).Credit("2", 2m).Credit("3", 3m);
        var ids = new Queue<string>([EntryIds.New(), EntryIds.New(), taken]);

        Assert.That(() => Run(database.Channels, backend, feedId, ids.Dequeue), Throws.Exception);

        Assert.That(await Entries(database.Channels, feedId), Is.Empty);
        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.IntakePosition, Is.Null);
        Assert.That(feed.LastSequenceNumber, Is.Zero);
    }

    [Test]
    public async Task A_feed_that_moved_under_the_run_gets_nothing_and_the_run_ends()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m);
        canned.Override = _ =>
        {
            using var connection = new SqlConnection(database.Channels);
            connection.Open();
            using var command = new SqlCommand($"UPDATE channels.Feed SET IntakePosition = N'elsewhere' WHERE FeedId = {feedId}", connection);
            command.ExecuteNonQuery();
            return null;
        };

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.FeedMoved));

        Assert.That(await Entries(database.Channels, feedId), Is.Empty);
        Assert.That((await FeedById(database.Channels, feedId)).IntakePosition, Is.EqualTo("elsewhere"));
    }

    [Test]
    public async Task An_entry_appended_to_one_feed_changes_nothing_of_another()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var (_, otherFeed) = await StartedFeed(database.Channels);
        var before = await FeedById(database.Channels, otherFeed);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 100m);

        await Run(database.Channels, backend, feedId);

        var after = await FeedById(database.Channels, otherFeed);
        Assert.That(after.IntakePosition, Is.EqualTo(before.IntakePosition));
        Assert.That(after.LastSequenceNumber, Is.EqualTo(before.LastSequenceNumber));
        Assert.That(after.LastStatementBalance, Is.EqualTo(before.LastStatementBalance));
        Assert.That(await Entries(database.Channels, otherFeed), Is.Empty);
    }

    internal static Task<RunEnd> Run(string connectionString, CannedBackend backend, int feedId, Func<string>? ids = null, TimeProvider? time = null, IKnownBookings? bookings = null,
        BusinessDate? businessDate = null, ILogger<IntakeRun>? log = null, Func<string>? statementIds = null) =>
        new IntakeRun(Contexts(connectionString), backend, bookings ?? new NoBookings(), time ?? new FakeTimeProvider(Now), log ?? NullLogger<IntakeRun>.Instance, Alerts.Quiet(), ids, statementIds)
            .Run(feedId, businessDate, CancellationToken.None);
}
