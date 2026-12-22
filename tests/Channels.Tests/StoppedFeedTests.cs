using System.Net;
using MyBank.Channels.Domain;
using MyBank.Channels.Feeds;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;

namespace MyBank.Channels.Tests;

/// <summary>CH3 R22: a stopped feed is served up to its serving limit, and is feedStopped there.</summary>
public class StoppedFeedTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");

    [Test]
    public async Task At_the_serving_limit_the_feed_is_stopped_and_below_it_the_entries_come_as_before()
    {
        var feed = await StoppedAtThree((await TestRun.SharedDatabase()).Channels);

        Assert.That(await feed.Read(await feed.CursorAfter(3)), Is.EqualTo(new ReadFeedOutcome.Stopped()));

        var whole = await feed.Page();
        Assert.That(whole.Entries.Select(entry => entry.SequenceNumber), Is.EqualTo(new long[] { 1, 2, 3 }));
        Assert.That(whole.HasMore, Is.False);
        var second = await feed.Page(await feed.CursorAfter(1), limit: 1);
        Assert.That(second.Entries.Select(entry => entry.SequenceNumber), Is.EqualTo(new long[] { 2 }));
        Assert.That(second.HasMore, Is.True);
    }

    [Test]
    public async Task A_feed_that_stopped_before_its_first_check_agreed_is_stopped_from_the_start()
    {
        var feed = await ServedFeed.Empty((await TestRun.SharedDatabase()).Channels);
        feed.Canned.Credit("1", 1m).Balance = Money.Of(2m, Nzd);
        await feed.Run();

        Assert.That(await feed.Read(), Is.EqualTo(new ReadFeedOutcome.Stopped()));
        Assert.That(await feed.Read(Cursor.Write(Place.Start(feed.FeedId))), Is.EqualTo(new ReadFeedOutcome.Stopped()));
    }

    [Test]
    public async Task An_unknown_cursor_on_a_stopped_feed_is_unknown()
    {
        var feed = await StoppedAtThree((await TestRun.SharedDatabase()).Channels);

        Assert.That(await feed.Read(await feed.CursorAfter(4)), Is.EqualTo(new ReadFeedOutcome.UnknownCursor()));
    }

    [Test]
    public async Task Another_feed_of_the_same_caller_is_served_as_always()
    {
        var database = await TestRun.SharedDatabase();
        var stopped = await StoppedAtThree(database.Channels);
        var other = await ServedFeed.OfFive(database.Channels, stopped.Caller);

        Assert.That((await other.Page(await other.CursorAfter(5))).Entries, Is.Empty);
        Assert.That((await other.Page()).Entries, Has.Count.EqualTo(5));
    }

    [Test]
    public async Task After_a_check_that_agrees_the_entries_that_were_held_back_come()
    {
        var feed = await StoppedAtThree((await TestRun.SharedDatabase()).Channels);
        feed.Canned.Balance = null;
        await feed.Run();

        var page = await feed.Page(await feed.CursorAfter(3));

        Assert.That(page.Entries.Select(entry => entry.SequenceNumber), Is.EqualTo(new long[] { 4, 5 }));
    }

    [Test]
    public async Task The_route_answers_503_feed_stopped_and_says_nothing_of_the_stop()
    {
        var database = await TestRun.SharedDatabase();
        var feed = await StoppedAtThree(database.Channels);
        await using var program = await FeedRouteTests.Program(database.Channels, feed.Caller);

        using var response = await program.Client.GetAsync($"{FeedRouteTests.Path(feed.Account)}?cursor={await feed.CursorAfter(3)}");

        var body = await Responses.IsError(response, HttpStatusCode.ServiceUnavailable, "feedStopped");
        Assert.That(body.TryGetProperty("detail", out _), Is.False);
        // The trace id is left out: it is random digits, and may hold any three of them.
        var said = body.GetRawText().Replace(body.GetProperty("traceId").GetString()!, string.Empty, StringComparison.Ordinal);
        Assert.That(said, Does.Not.Contain("balanceDiffers").And.Not.Contain("120").And.Not.Contain("NZD"));
    }

    /// <summary>The feed of the test list, with three entries served, five in the store, and a check that did not agree.</summary>
    private static async Task<ServedFeed> StoppedAtThree(string connectionString)
    {
        var feed = await ServedFeed.Empty(connectionString);
        feed.Canned.Credit("1", 100m).Debit("2", 30m).Credit("3", 50m);
        await feed.Run();
        feed.Canned.Debit("4", 20m).Credit("5", 25m).Balance = Money.Of(1m, Nzd);
        await feed.Run();
        return feed;
    }
}
