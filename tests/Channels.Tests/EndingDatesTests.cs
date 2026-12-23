using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MyBank.Channels.Intake;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.Support.ServedFeed;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>
/// CH8 R10, R11, R14, R16, R17 and R19: a check that agreed ends the business dates before the backend's. Every test ends
/// with the invariants of the store, those of the statement days among them.
/// </summary>
public class EndingDatesTests
{
    /// <summary>The three days that the first check of the feed ends, as the tests write a day.</summary>
    private static readonly string[] FirstThree = ["5: 0-1, 0.00 100.00", "6: 1-3, 100.00 120.00", "7: 3-3, 120.00 120.00"];

    [Test]
    public async Task The_first_check_ends_every_date_from_the_first_entry_to_the_day_before_the_backends()
    {
        var feed = await OfFourDates(await Store());

        Assert.That(await feed.Run(), Is.EqualTo(RunEnd.Done));

        await AssertDays(feed, next: 8, FirstThree);
        var days = await feed.Days();
        Assert.That(days.Select(day => day.StatementId), Is.Unique.And.All.Match("^[0-9a-f]{32}$"));
        Assert.That(days.Select(day => (day.EndedAt, day.Currency.Code)), Has.All.EqualTo((Now, "NZD")));
        Assert.That(Ends(feed), Has.Count.EqualTo(1));
        Assert.That(Ends(feed)[0], Does.Contain(feed.Account).And.Contains("2026-12-05").And.Contains("2026-12-07").And.Match(@"\b3\b"));
    }

    [Test]
    public async Task A_second_run_on_the_same_date_ends_nothing_more_and_says_nothing()
    {
        var feed = await OfFourDates(await Store());
        await feed.Run();
        var before = await feed.Days();

        await feed.Run();

        await AssertDays(feed, next: 8, FirstThree);
        Assert.That((await feed.Days()).Select(day => day.StatementId), Is.EqualTo(before.Select(day => day.StatementId)));
        Assert.That(Ends(feed), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task When_the_date_moves_the_next_run_ends_the_date_before_it()
    {
        var feed = await OfFourDates(await Store());
        await feed.Run();

        await feed.RunOn(9);

        await AssertDays(feed, next: 9, [.. FirstThree, "8: 3-5, 120.00 125.00"]);
    }

    [Test]
    public async Task Several_dates_that_ended_with_nothing_booked_are_as_many_days_with_no_entry()
    {
        var feed = await OfFourDates(await Store());
        await feed.RunOn(9);

        await feed.RunOn(12);

        await AssertDays(
            feed, next: 12, [.. FirstThree, "8: 3-5, 120.00 125.00", "9: 5-5, 125.00 125.00", "10: 5-5, 125.00 125.00", "11: 5-5, 125.00 125.00"]);
    }

    [Test]
    public async Task A_check_that_does_not_agree_ends_no_date_and_the_one_that_agrees_after_it_ends_all_that_were_due()
    {
        var feed = await OfFourDates(await Store());
        await feed.Run();
        feed.Canned.Balance = Money.Of(9m, feed.Canned.Currency);

        await feed.RunOn(10);

        Assert.That((await feed.Row()).StopReason, Is.EqualTo("balanceDiffers"));
        await AssertDays(feed, next: 8, FirstThree);

        feed.Canned.Balance = null;
        await feed.Run();

        Assert.That((await feed.Row()).StopReason, Is.Null);
        await AssertDays(feed, next: 10, [.. FirstThree, "8: 3-5, 120.00 125.00", "9: 5-5, 125.00 125.00"]);
    }

    [Test]
    public async Task A_run_that_stops_at_an_item_ends_no_date()
    {
        var feed = await OfFourDates(await Store());
        await feed.Run();
        feed.Canned.Add(feed.Canned.MovementOf("6", Backends.Port.Domain.Direction.Credit, 1m, booked: December(9), currency: "JPY"));

        Assert.That(await feed.RunOn(9), Is.EqualTo(RunEnd.Stopped));

        await AssertDays(feed, next: 8, FirstThree);
    }

    [Test]
    public async Task A_run_that_ends_before_its_check_ends_no_date()
    {
        var feed = await OfFourDates(await Store());
        await feed.Run();
        feed.Canned.PageSize = 1;
        feed.Canned.Credit("6", 1m, booked: December(9)).Credit("7", 1m, booked: December(9));
        feed.Canned.Override = position => position?.Text == "after:6" ? new Backends.Port.Domain.ActivityAnswer.Unreachable("away") : null;

        Assert.That(await feed.RunOn(9), Is.EqualTo(RunEnd.Unreachable));

        Assert.That(await feed.Stored(), Has.Count.EqualTo(6));
        await AssertDays(feed, next: 8, FirstThree);
    }

    [Test]
    public async Task A_date_that_falls_back_ends_nothing_and_takes_nothing_back()
    {
        var feed = await OfFourDates(await Store());
        await feed.RunOn(9);
        var before = await feed.Days();

        await feed.RunOn(6);

        await AssertDays(feed, next: 9, [.. FirstThree, "8: 3-5, 120.00 125.00"]);
        Assert.That((await feed.Days()).Select(day => day.StatementId), Is.EqualTo(before.Select(day => day.StatementId)));
    }

    [Test]
    public async Task A_feed_with_no_entry_begins_with_the_date_that_was_open_at_its_first_check()
    {
        var feed = await Empty(await Store());

        await feed.RunOn(8);
        await AssertDays(feed, next: 8);

        await feed.RunOn(9);
        await AssertDays(feed, next: 9, "8: 0-0, 0.00 0.00");

        feed.Canned.Credit("1", 40m, booked: December(9));
        await feed.RunOn(10);
        await AssertDays(feed, next: 10, "8: 0-0, 0.00 0.00", "9: 0-1, 0.00 40.00");
    }

    [Test]
    public async Task A_feed_that_was_there_before_its_statement_days_begins_as_at_a_first_check()
    {
        var feed = await OfFourDates(await Store());
        feed.BusinessDate = null;
        await feed.Run();
        await feed.Run();
        Assert.That(((await feed.Row()).ServingLimit, (await feed.Row()).NextStatementDate), Is.EqualTo((5L, (BusinessDate?)null)));

        await feed.RunOn(8);

        await AssertDays(feed, next: 8, FirstThree);
    }

    [Test]
    public async Task A_transaction_that_fails_after_two_days_leaves_no_day_no_check_and_the_limit_as_it_was()
    {
        var store = await Store();
        var feed = await OfFourDates(store);
        var made = 0;

        // The third id does not fit its column: SQL Server refuses that row, after the two before it.
        Assert.That(
            async () => await feed.Run(statementIds: () => ++made < 3 ? EntryIds.New() : new string('a', 36)),
            Throws.InstanceOf<DbUpdateException>());

        Assert.That(made, Is.EqualTo(3));
        Assert.That(await feed.Days(), Is.Empty);
        Assert.That(await Checks(store, feed.FeedId), Is.Empty);
        Assert.That(await feed.Stored(), Is.Empty);
        var row = await feed.Row();
        Assert.That((row.ServingLimit, row.LastSequenceNumber, row.NextStatementDate, row.IntakePosition), Is.EqualTo((0L, 0L, (BusinessDate?)null, (string?)null)));
        Assert.That(Ends(feed), Is.Empty);
    }

    [Test]
    public async Task An_entry_that_came_late_is_in_the_first_date_that_had_not_ended()
    {
        var feed = await OfFourDates(await Store());
        await feed.RunOn(9);
        var before = await feed.Days();
        feed.Canned.Credit("6", 5m, booked: December(6));

        await feed.RunOn(10);

        Assert.That((await feed.Row()).StopReason, Is.Null);
        await AssertDays(feed, next: 10, [.. FirstThree, "8: 3-5, 120.00 125.00", "9: 5-6, 125.00 130.00"]);
        Assert.That((await feed.Days()).Take(4).Select(day => day.StatementId), Is.EqualTo(before.Select(day => day.StatementId)));
    }

    [Test]
    public async Task Entries_that_come_with_the_check_that_ends_their_date_are_in_it()
    {
        var feed = await OfFourDates(await Store());
        feed.Canned.PageSize = 2;

        await feed.RunOn(9);

        await AssertDays(feed, next: 9, [.. FirstThree, "8: 3-5, 120.00 125.00"]);
    }

    private static async Task<string> Store() => (await TestRun.SharedDatabase()).Channels;

    /// <summary>The feed has exactly these days, each as "day: after-last, opening closing", and the invariants hold.</summary>
    private static async Task AssertDays(ServedFeed feed, int next, params string[] expected)
    {
        await Invariants.Hold(await Store(), feed.FeedId);
        Assert.That((await feed.Days()).Select(Text), Is.EqualTo(expected));
        Assert.That((await feed.Row()).NextStatementDate, Is.EqualTo(December(next)));
    }

    private static string Text(StatementDayRecord day) => string.Create(
        CultureInfo.InvariantCulture,
        $"{day.StatementDate.ToDateOnly().Day}: {day.AfterSequenceNumber}-{day.LastSequenceNumber}, {day.OpeningBalance} {day.ClosingBalance}");

    /// <summary>What the runs logged of dates that ended (R19).</summary>
    private static List<string> Ends(ServedFeed feed) => [.. feed.RunLog.At(LogLevel.Information).Select(entry => entry.Message)];
}
