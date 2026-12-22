using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.IntakePageTests;
using static MyBank.Channels.Tests.PageIntakeTests;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R38: each piece of activity is taken in once, and one that comes again with other content cannot be.</summary>
public class IntakeOnceTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly BusinessDate Date = BusinessDate.Of(2026, 12, 6);
    private static readonly BusinessDate Valued = BusinessDate.Of(2026, 12, 3);

    [Test]
    public async Task A_page_that_arrives_twice_appends_nothing_the_second_time_and_the_position_moves()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 100m).Debit("2", 30m).Credit("3", 5.50m);
        await Run(database.Channels, backend, feedId);
        var again = canned.Items;
        canned.Override = position => position?.Text == "after:3"
            ? new ActivityAnswer.Found(ActivityPage.Of(again, IntakePosition.Of("after:6"), isLast: true, Money.Of(75.50m, Nzd)))
            : null;

        await Run(database.Channels, backend, feedId);

        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(3));
        Assert.That((await FeedById(database.Channels, feedId)).IntakePosition, Is.EqualTo("after:6"));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task A_page_of_five_of_which_the_feed_has_three_appends_two()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 1m).Credit("2", 2m).Credit("3", 3m);
        await Run(database.Channels, backend, feedId);
        var five = canned.Items.Concat([canned.MovementOf("4", Direction.Credit, 4m), canned.MovementOf("5", Direction.Credit, 5m)]).ToList();
        canned.Override = position => position?.Text == "after:3"
            ? new ActivityAnswer.Found(ActivityPage.Of(five, IntakePosition.Of("after:5"), isLast: true, Money.Of(15m, Nzd)))
            : null;

        await Run(database.Channels, backend, feedId);

        var entries = await Entries(database.Channels, feedId);
        Assert.That(entries.Select(entry => entry.SourceId), Is.EqualTo(new[] { "1", "2", "3", "4", "5" }));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task An_undoing_the_feed_already_has_appends_nothing_when_it_is_given_again()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 100m).Undo("2", undoes: "1");
        await Run(database.Channels, backend, feedId);
        var undoing = canned.Items[1];
        canned.Override = position => position?.Text == "after:2"
            ? new ActivityAnswer.Found(ActivityPage.Of([undoing], IntakePosition.Of("after:3"), isLast: true, Money.Zero(Nzd)))
            : null;

        await Run(database.Channels, backend, feedId);

        Assert.That(await Entries(database.Channels, feedId), Has.Count.EqualTo(2));
        await Invariants.Hold(database.Channels, feedId);
    }

    private static IEnumerable<TestCaseData> Changed()
    {
        yield return new TestCaseData(Direction.Credit, 101m, Date, Valued, MovementKind.Ordinary).SetName("Another amount");
        yield return new TestCaseData(Direction.Debit, 100m, Date, Valued, MovementKind.Ordinary).SetName("Another direction");
        yield return new TestCaseData(Direction.Credit, 100m, Date.AddDays(1), Valued, MovementKind.Ordinary).SetName("Another booking date");
        yield return new TestCaseData(Direction.Credit, 100m, Date, Valued.AddDays(1), MovementKind.Ordinary).SetName("Another value date");
        yield return new TestCaseData(Direction.Credit, 100m, Date, Valued, MovementKind.Interest).SetName("Another kind");
    }

    [TestCaseSource(nameof(Changed))]
    public void A_movement_given_again_with_other_content_cannot_be_taken_in(Direction direction, decimal amount, BusinessDate booked, BusinessDate valued, MovementKind kind)
    {
        var again = Movement.Of(Source("1"), direction, Money.Of(amount, Nzd), booked, valued, kind);

        var result = PageIntake.TakeIn(Fed(), [again], Known(Stored("1")), PageBookings.None, Ids(1), DateTimeOffset.UnixEpoch);

        Assert.That(result, Is.EqualTo(new PageIntakeResult.CannotTakeIn("itemChanged", Source("1"), null)));
    }

    [Test]
    public void A_movement_given_again_with_the_same_content_is_passed_over()
    {
        var again = Movement.Of(Source("1"), Direction.Credit, Money.Of(100.00m, Nzd), Date, Valued, MovementKind.Ordinary);

        var result = PageIntake.TakeIn(Fed(), [again], Known(Stored("1")), PageBookings.None, Ids(1), DateTimeOffset.UnixEpoch);

        Assert.That(((PageIntakeResult.Taken)result).Entries, Is.Empty);
    }

    [Test]
    public void An_undoing_given_again_that_names_another_movement_cannot_be_taken_in()
    {
        var undoing = Stored("3") with { MadeFrom = EntryOrigin.Undoing, Direction = Direction.Debit, Undoes = Source("1") };
        var again = Undoing.Of(Source("3"), Source("2"), Date, Valued);

        var result = PageIntake.TakeIn(Fed(), [again], Known(Stored("1"), Stored("2"), undoing), PageBookings.None, Ids(1), DateTimeOffset.UnixEpoch);

        Assert.That(result, Is.EqualTo(new PageIntakeResult.CannotTakeIn("itemChanged", Source("3"), null)));
    }

    [Test]
    public void A_movement_whose_source_reference_an_undoing_has_cannot_be_taken_in()
    {
        var undoing = Stored("3") with { MadeFrom = EntryOrigin.Undoing, Direction = Direction.Debit, Undoes = Source("1") };
        var again = Movement.Of(Source("3"), Direction.Debit, Money.Of(100m, Nzd), Date, Valued, MovementKind.Ordinary);

        var result = PageIntake.TakeIn(Fed(), [again], Known(Stored("1"), undoing), PageBookings.None, Ids(1), DateTimeOffset.UnixEpoch);

        Assert.That(result, Is.EqualTo(new PageIntakeResult.CannotTakeIn("itemChanged", Source("3"), null)));
    }

    private static FeedState Fed() => new(AccountNumber.Of("99-0001-0000002-000"), Nzd, 1, Money.Of(100m, Nzd));

    private static KnownEntry Stored(string id) =>
        new(Source(id), "e" + id, EntryOrigin.Movement, Direction.Credit, Money.Of(100m, Nzd), Date, Valued, MovementKind.Ordinary, BookingReference: null, Undoes: null, IsUndone: false);

    private static Dictionary<SourceReference, KnownEntry> Known(params KnownEntry[] entries) => entries.ToDictionary(entry => entry.Source);
}
