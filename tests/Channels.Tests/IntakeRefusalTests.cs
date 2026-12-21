using Microsoft.Extensions.Time.Testing;
using MyBank.Backends.Port.Domain;
using MyBank.Channels.Intake;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.IntakePageTests;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH2 R39 and the stop of R44: a page with an item that cannot be taken in appends nothing, does not move the
/// position, and stops the feed with the reason and the item's source reference.
/// </summary>
public class IntakeRefusalTests
{
    private static readonly BusinessDate Date = CannedAccount.DefaultDate;

    private static IEnumerable<TestCaseData> Refused()
    {
        yield return Case("An unreadable item with a source reference", "itemUnreadable", "9", canned => canned.Credit("1", 1m).Add(new UnreadableItem("an amount of 1.005 NZD", canned.Source("9"))));
        yield return Case("An unreadable item with no source reference", "itemUnreadable", null, canned => canned.Credit("1", 1m).Add(new UnreadableItem("the currency XXX", null)));
        yield return Case("A movement in another currency", "itemCurrency", "2", canned => canned.Credit("1", 1m).Add(canned.MovementOf("2", Direction.Credit, 1.00m, currency: "USD")));
        yield return Case("An undoing of a source reference the feed does not have", "itemUndoesUnknown", "2", canned => canned.Credit("1", 1m).Undo("2", undoes: "7"));
        yield return Case("An undoing of a movement that comes after it", "itemUndoesUnknown", "2", canned => canned.Credit("1", 1m).Undo("2", undoes: "3").Credit("3", 1m));
        yield return Case("An undoing of an undoing", "itemUndoesUndoing", "3", canned => canned.Credit("1", 1m).Undo("2", undoes: "1").Undo("3", undoes: "2"));
        yield return Case("A second undoing of one movement", "itemUndoneTwice", "3", canned => canned.Credit("1", 1m).Undo("2", undoes: "1").Undo("3", undoes: "1"));
        yield return Case("A source reference the feed has, with another amount", "itemChanged", "1", canned => canned.Credit("1", 1m).Credit("1", 2m));
        yield return Case("A credit past fifteen digits", "itemBalanceRange", "2", canned => canned.Credit("1", 999999999999999.99m).Credit("2", 0.01m));
    }

    private static TestCaseData Case(string name, string reason, string? source, Action<CannedAccount> activity) =>
        new TestCaseData(reason, source, activity).SetName(name);

    [TestCaseSource(nameof(Refused))]
    public async Task A_page_with_an_item_that_cannot_be_taken_in_stops_the_feed_and_takes_nothing_in(string reason, string? source, Action<CannedAccount> activity)
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        activity(backend.Account(account));

        Assert.That(await Run(database.Channels, backend, feedId), Is.EqualTo(RunEnd.Stopped));

        Assert.That(await Entries(database.Channels, feedId), Is.Empty, "nothing of the page, the items before the bad one included");
        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.IntakePosition, Is.Null);
        Assert.That(feed.LastSequenceNumber, Is.Zero);
        Assert.That(feed.ServingLimit, Is.Zero);
        Assert.That(feed.StoppedSince, Is.EqualTo(Now));
        Assert.That(feed.StopReason, Is.EqualTo(reason));
        Assert.That(feed.StopItemBackend, Is.EqualTo(source is null ? null : CannedBackend.DefaultName));
        Assert.That(feed.StopItemId, Is.EqualTo(source));
        Assert.That(await Checks(database.Channels, feedId), Is.Empty);
    }

    [Test]
    public async Task A_bad_item_in_second_place_of_three_keeps_the_first_out_too()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 1m).Add(new UnreadableItem("no amount", null)).Credit("3", 3m);

        await Run(database.Channels, backend, feedId);

        Assert.That(await Entries(database.Channels, feedId), Is.Empty);
        Assert.That((await FeedById(database.Channels, feedId)).StopReason, Is.EqualTo("itemUnreadable"));
    }

    [Test]
    public async Task The_page_is_read_again_and_stops_at_the_same_item_since_the_first_instant()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m).Add(new UnreadableItem("no amount", null));
        var time = new FakeTimeProvider(Now);
        await Run(database.Channels, backend, feedId, time: time);
        time.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await Run(database.Channels, backend, feedId, time: time), Is.EqualTo(RunEnd.Stopped));

        Assert.That(canned.Calls, Is.EqualTo(2));
        Assert.That(await Entries(database.Channels, feedId), Is.Empty);
        var feed = await FeedById(database.Channels, feedId);
        Assert.That(feed.StoppedSince, Is.EqualTo(Now));
        Assert.That(feed.StopReason, Is.EqualTo("itemUnreadable"));
    }

    [Test]
    public async Task When_the_backend_puts_the_item_right_the_next_run_takes_the_whole_page_in()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account);
        canned.Credit("1", 1m).Add(new UnreadableItem("no amount", canned.Source("2"))).Credit("3", 3m);
        await Run(database.Channels, backend, feedId);
        canned.Replace(1, canned.MovementOf("2", Direction.Credit, 2m));

        await Run(database.Channels, backend, feedId);

        Assert.That((await Entries(database.Channels, feedId)).Select(entry => entry.SourceId), Is.EqualTo(new[] { "1", "2", "3" }));
        await Invariants.Hold(database.Channels, feedId);
    }
}
