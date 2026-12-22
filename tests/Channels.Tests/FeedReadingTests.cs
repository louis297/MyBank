using Microsoft.Data.SqlClient;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH3 R17, R19 to R21, R23, R24 and R26: reading a page of a feed, against a test database, connected as the module
/// login of Channels. The use case is given no backend.
/// </summary>
public class FeedReadingTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task From_the_start_the_five_entries_come_in_order()
    {
        var feed = await ServedFeed.OfFive((await TestRun.SharedDatabase()).Channels);

        var page = await feed.Page();

        Assert.That(page.Entries.Select(entry => entry.EntryId), Is.EqualTo((await feed.Stored()).Select(entry => entry.EntryId)));
        Assert.That(page.Entries.Select(entry => entry.Amount.Amount), Is.EqualTo(new[] { 100m, 30m, 50m, 20m, 25m }));
        Assert.That(page.HasMore, Is.False);
        Assert.That(Cursor.Write(page.After), Is.EqualTo(await feed.CursorAfter(5)));
        Assert.That(page.StatementBalance, Is.EqualTo(Money.Of(125m, Nzd)));
    }

    [Test]
    public async Task With_a_limit_of_two_the_pages_follow_each_other()
    {
        var feed = await ServedFeed.OfFive((await TestRun.SharedDatabase()).Channels);

        string? cursor = null;
        var seen = new List<(string Numbers, bool HasMore, decimal Balance)>();
        for (var n = 0; n < 4; n++)
        {
            var page = await feed.Page(cursor, limit: 2);
            seen.Add((string.Join(" ", page.Entries.Select(entry => entry.SequenceNumber)), page.HasMore, page.StatementBalance.Amount));
            cursor = Cursor.Write(page.After);
        }

        Assert.That(seen, Is.EqualTo(new[] { ("1 2", true, 70m), ("3 4", true, 100m), ("5", false, 125m), ("", false, 125m) }));
    }

    [Test]
    public async Task A_page_that_holds_the_last_entry_has_no_more()
    {
        var feed = await ServedFeed.OfFive((await TestRun.SharedDatabase()).Channels);

        var page = await feed.Page(limit: 5);

        Assert.That(page.Entries, Has.Count.EqualTo(5));
        Assert.That(page.HasMore, Is.False);
    }

    [Test]
    public async Task At_the_end_the_page_is_empty_with_the_same_cursor_and_the_balance_there()
    {
        var feed = await ServedFeed.OfFive((await TestRun.SharedDatabase()).Channels);
        var end = await feed.CursorAfter(5);

        var page = await feed.Page(end);

        Assert.That(page.Entries, Is.Empty);
        Assert.That(page.HasMore, Is.False);
        Assert.That(Cursor.Write(page.After), Is.EqualTo(end));
        Assert.That(page.StatementBalance, Is.EqualTo(Money.Of(125m, Nzd)));
    }

    [TestCase("NZD")]
    [TestCase("JPY")]
    public async Task A_feed_with_no_entry_gives_an_empty_page_at_the_start_with_a_balance_of_zero(string currency)
    {
        var feed = await ServedFeed.Empty((await TestRun.SharedDatabase()).Channels, currency);

        var page = await feed.Page();

        Assert.That(page.Entries, Is.Empty);
        Assert.That(page.HasMore, Is.False);
        Assert.That(page.After, Is.EqualTo(Place.Start(feed.FeedId)));
        Assert.That(page.StatementBalance, Is.EqualTo(Money.Zero(Currency.FromCode(currency))));
    }

    [Test]
    public async Task No_cursor_and_the_cursor_of_the_start_give_the_same_page()
    {
        var feed = await ServedFeed.OfFive((await TestRun.SharedDatabase()).Channels);

        await IsSame(await feed.Page(), () => feed.Page(Cursor.Write(Place.Start(feed.FeedId))));
    }

    [Test]
    public async Task Nothing_above_the_serving_limit_is_given_or_counted()
    {
        var feed = await ServedFeed.OfFiveServedToThree((await TestRun.SharedDatabase()).Channels);
        Assert.That(await feed.Stored(), Has.Count.EqualTo(5), "the store holds five entries");

        var page = await feed.Page();
        Assert.That(page.Entries.Select(entry => entry.SequenceNumber), Is.EqualTo(new long[] { 1, 2, 3 }));
        Assert.That(page.HasMore, Is.False);
        Assert.That(page.StatementBalance, Is.EqualTo(Money.Of(120m, Nzd)));

        var end = await feed.Page(Cursor.Write(page.After));
        Assert.That(end.Entries, Is.Empty);
        Assert.That(end.HasMore, Is.False);
        Assert.That(end.StatementBalance, Is.EqualTo(Money.Of(120m, Nzd)));
    }

    [Test]
    public async Task A_feed_of_101_entries_gives_a_page_of_100_and_a_page_of_one()
    {
        var feed = await ServedFeed.Empty((await TestRun.SharedDatabase()).Channels);
        for (var n = 1; n <= 101; n++)
        {
            feed.Canned.Credit($"{n}", 1m);
        }

        await feed.Run();

        var first = await feed.Page();
        var second = await feed.Page(Cursor.Write(first.After));
        Assert.That((first.Entries.Count, first.HasMore, first.StatementBalance.Amount), Is.EqualTo((100, true, 100m)));
        Assert.That((second.Entries.Count, second.HasMore, second.StatementBalance.Amount), Is.EqualTo((1, false, 101m)));
    }

    [Test]
    public async Task The_same_cursor_gives_the_same_entries_and_more_only_after_them()
    {
        var feed = await ServedFeed.OfFive((await TestRun.SharedDatabase()).Channels);
        var requests = new (string? Cursor, int Limit)[] { (null, 100), (null, 2), (await feed.CursorAfter(2), 2), (await feed.CursorAfter(5), 100) };
        var before = new List<FeedPage>();
        foreach (var (cursor, limit) in requests)
        {
            before.Add(await feed.Page(cursor, limit));
            await IsSame(before[^1], () => feed.Page(cursor, limit));
        }

        feed.Canned.Debit("6", 5m).Credit("7", 1m);
        await feed.Run();

        await IsSame(before[2], () => feed.Page(requests[2].Cursor, requests[2].Limit));
        var whole = await feed.Page();
        Assert.That(whole.Entries.Take(5), Is.EqualTo(before[0].Entries));
        Assert.That(whole.Entries, Has.Count.EqualTo(7));
        var more = await feed.Page(requests[3].Cursor);
        Assert.That(more.Entries.Select(entry => entry.SequenceNumber), Is.EqualTo(new long[] { 6, 7 }));
    }

    [Test]
    public async Task The_account_is_unknown_to_nobody_to_another_and_with_no_feed_or_a_feed_given_to_nobody()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.OfFive(database.Channels);
        var other = await MadeCustomer(database.Channels);
        var (givenToNobody, _) = await StartedFeed(database.Channels);

        Assert.That(await feed.Read(caller: CustomerId()), Is.EqualTo(new ReadFeedOutcome.UnknownAccount()), "a caller that is nobody");
        Assert.That(await feed.Read(caller: feed.Caller.ToUpperInvariant()), Is.EqualTo(new ReadFeedOutcome.UnknownAccount()), "a name in capitals");
        Assert.That(await feed.Read(caller: other), Is.EqualTo(new ReadFeedOutcome.UnknownAccount()), "another corporate customer");
        Assert.That(await feed.Read(account: Account()), Is.EqualTo(new ReadFeedOutcome.UnknownAccount()), "no feed");
        Assert.That(await feed.Read(account: givenToNobody), Is.EqualTo(new ReadFeedOutcome.UnknownAccount()), "given to nobody");
        Assert.That(await feed.Read(cursor: "abc", caller: other), Is.EqualTo(new ReadFeedOutcome.UnknownAccount()), "the account comes before the cursor");
        Assert.That(feed.Warnings, Is.Empty);
    }

    [Test]
    public async Task A_cursor_that_names_no_served_entry_of_the_feed_is_unknown_and_is_logged()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.OfFiveServedToThree(database.Channels);
        var other = await ServedFeed.OfFive(database.Channels, feed.Caller);
        var stored = await feed.Stored();
        string[] cursors =
        [
            "abc",
            new string('A', 200),
            await other.CursorAfter(2),
            Cursor.Write(Place.Start(other.FeedId)),
            Cursor.Write(Place.After(feed.FeedId, 3, stored[1].EntryId)),
            await feed.CursorAfter(4),
            Cursor.Write(Place.After(feed.FeedId, 6, stored[1].EntryId)),
        ];

        foreach (var cursor in cursors)
        {
            var before = feed.Warnings.Count;
            Assert.That(await feed.Read(cursor), Is.EqualTo(new ReadFeedOutcome.UnknownCursor()), cursor);
            Assert.That(feed.Warnings, Has.Count.EqualTo(before + 1), cursor);
            Assert.That(feed.Warnings[^1].Message, Does.Contain(feed.Caller).And.Contain(feed.Account).And.Contain(cursor));
        }
    }

    [Test]
    public async Task A_page_is_read_while_a_transaction_holds_the_feeds_row()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await ServedFeed.OfFive(database.Channels);
        await using var connection = new SqlConnection(database.Channels);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand(
            $"SELECT FeedId FROM channels.Feed WITH (UPDLOCK) WHERE FeedId = {feed.FeedId}; UPDATE channels.Feed SET IntakePosition = N'elsewhere' WHERE FeedId = {feed.FeedId};",
            connection,
            transaction);
        await command.ExecuteNonQueryAsync();

        var read = feed.Page();

        Assert.That(await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(4))), Is.SameAs(read), "the read waited for the lock");
        Assert.That((await read).Entries, Has.Count.EqualTo(5));
    }

    [Test]
    public async Task A_page_has_the_time_of_the_last_check_that_agreed_whatever_its_cursor()
    {
        var feed = await ServedFeed.Empty((await TestRun.SharedDatabase()).Channels);
        Assert.That(await CheckedAt(feed), Is.Null, "before the first run");
        feed.Canned.Credit("1", 1m).Credit("2", 1m);
        await feed.Run();
        Assert.That(await CheckedAt(feed), Is.EqualTo(Now));

        feed.Time.Advance(TimeSpan.FromMinutes(1));
        await feed.Run();
        Assert.That(await CheckedAt(feed, await feed.CursorAfter(1)), Is.EqualTo(Now.AddMinutes(1)), "a page with an old cursor");

        feed.Canned.Balance = Money.Of(9m, Nzd);
        feed.Time.Advance(TimeSpan.FromMinutes(1));
        await feed.Run();
        Assert.That(await CheckedAt(feed), Is.EqualTo(Now.AddMinutes(1)), "after a check that does not agree");
    }

    [Test]
    public async Task An_entry_has_what_the_store_has()
    {
        var feed = await ServedFeed.Empty((await TestRun.SharedDatabase()).Channels);
        feed.Canned
            .Credit("1", 100m, valued: BusinessDate.Of(2026, 12, 2))
            .Credit("2", 5m, MovementKind.Interest)
            .Debit("3", 1m, MovementKind.Tax)
            .Undo("4", "2");
        await feed.Run();

        var entries = (await feed.Page()).Entries;

        Assert.That(entries.Select(entry => entry.Kind), Is.EqualTo(new[] { MovementKind.Ordinary, MovementKind.Interest, MovementKind.Tax, MovementKind.Interest }));
        Assert.That(entries.Select(entry => entry.Direction), Is.EqualTo(new[] { Direction.Credit, Direction.Credit, Direction.Debit, Direction.Debit }));
        Assert.That(entries.Select(entry => entry.ReturnOf), Is.EqualTo(new[] { null, null, null, entries[1].EntryId }));
        Assert.That(entries[3].Amount, Is.EqualTo(entries[1].Amount));
        Assert.That(entries[0].ValueDate, Is.EqualTo(BusinessDate.Of(2026, 12, 2)));
        Assert.That(entries[0].BookingDate, Is.EqualTo(CannedAccount.DefaultDate));
    }

    private static async Task<DateTimeOffset?> CheckedAt(ServedFeed feed, string? cursor = null) =>
        ((ReadFeedOutcome.Page)await feed.Read(cursor)).LastAgreedCheckAt;

    private static async Task IsSame(FeedPage page, Func<Task<FeedPage>> again)
    {
        var second = await again();
        Assert.That(second.Entries, Is.EqualTo(page.Entries));
        Assert.That((second.After, second.StatementBalance, second.HasMore), Is.EqualTo((page.After, page.StatementBalance, page.HasMore)));
    }
}
