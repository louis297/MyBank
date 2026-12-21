using MyBank.Backends.Port.Domain;
using MyBank.Channels.Store;
using MyBank.Channels.Tests.Support;
using MyBank.Primitives;
using MyBank.Testing;
using static MyBank.Channels.Tests.IntakePageTests;
using static MyBank.Channels.Tests.Support.StoreFixture;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R37: an undoing becomes an entry of its own, and an entry dated in the past is a new last entry.</summary>
public class IntakeUndoingTests
{
    private static readonly Currency Nzd = Currency.FromCode("NZD");
    private static readonly BusinessDate Later = BusinessDate.Of(2026, 12, 9);

    [Test]
    public async Task An_undoing_of_a_credit_is_a_debit_that_returns_the_credit_and_changes_no_earlier_entry()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 100m, MovementKind.Interest).Debit("2", 30m);
        await Run(database.Channels, backend, feedId);
        var before = await Entries(database.Channels, feedId);
        canned.Undo("3", undoes: "1", booked: Later, valued: BusinessDate.Of(2026, 12, 8));

        await Run(database.Channels, backend, feedId);

        var entries = await Entries(database.Channels, feedId);
        Assert.That(entries, Has.Count.EqualTo(3));
        var undoing = entries[2];
        Assert.That(undoing.SequenceNumber, Is.EqualTo(3));
        Assert.That(undoing.MadeFrom, Is.EqualTo("undoing"));
        Assert.That(undoing.Direction, Is.EqualTo("debit"));
        Assert.That(undoing.Amount, Is.EqualTo(Money.Of(100m, Nzd)));
        Assert.That(undoing.Kind, Is.EqualTo("interest"));
        Assert.That(undoing.ReturnOf, Is.EqualTo(entries[0].EntryId));
        Assert.That(undoing.BookingDate, Is.EqualTo(Later));
        Assert.That(undoing.ValueDate, Is.EqualTo(BusinessDate.Of(2026, 12, 8)));
        Assert.That((undoing.SourceBackend, undoing.SourceId), Is.EqualTo(("canned", "3")));
        Assert.That(undoing.StatementBalance, Is.EqualTo(Money.Of(-30m, Nzd)));
        Assert.That(entries.Take(2).Select(Text), Is.EqualTo(before.Select(Text)));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task An_undoing_of_a_debit_is_a_credit()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Debit("1", 30m).Undo("2", undoes: "1");

        await Run(database.Channels, backend, feedId);

        var entries = await Entries(database.Channels, feedId);
        Assert.That(entries[1].Direction, Is.EqualTo("credit"));
        Assert.That(entries[1].StatementBalance, Is.EqualTo(Money.Zero(Nzd)));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task An_undoing_in_the_same_page_as_its_movement_after_it_is_taken_in()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        backend.Account(account).Credit("1", 100m).Undo("2", undoes: "1");

        await Run(database.Channels, backend, feedId);

        var entries = await Entries(database.Channels, feedId);
        Assert.That(entries, Has.Count.EqualTo(2));
        Assert.That(entries[1].ReturnOf, Is.EqualTo(entries[0].EntryId));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task A_movement_dated_in_the_past_is_the_new_last_entry_and_no_earlier_row_changes()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 10m, booked: Later).Credit("2", 20m, booked: Later);
        await Run(database.Channels, backend, feedId);
        var before = await Entries(database.Channels, feedId);
        canned.Credit("3", 5m, booked: BusinessDate.Of(2026, 12, 6), valued: BusinessDate.Of(2026, 12, 3));

        await Run(database.Channels, backend, feedId);

        var entries = await Entries(database.Channels, feedId);
        Assert.That(entries[^1].SequenceNumber, Is.EqualTo(3));
        Assert.That(entries[^1].BookingDate, Is.EqualTo(BusinessDate.Of(2026, 12, 6)));
        Assert.That(entries[^1].ValueDate, Is.EqualTo(BusinessDate.Of(2026, 12, 3)));
        Assert.That(entries.Take(2).Select(Text), Is.EqualTo(before.Select(Text)));
        await Invariants.Hold(database.Channels, feedId);
    }

    [Test]
    public async Task A_posting_made_anew_lowers_the_last_balance_by_the_difference()
    {
        var database = await TestRun.SharedDatabase();
        var (account, feedId) = await StartedFeed(database.Channels);
        var backend = new CannedBackend();
        var canned = backend.Account(account).Credit("1", 500m).Credit("2", 38m, MovementKind.Interest);
        await Run(database.Channels, backend, feedId);
        var before = (await FeedById(database.Channels, feedId)).LastStatementBalance;
        canned.Undo("3", undoes: "2").Credit("4", 28m, MovementKind.Interest);

        await Run(database.Channels, backend, feedId);

        var entries = await Entries(database.Channels, feedId);
        Assert.That(entries.Skip(2).Select(entry => (entry.MadeFrom, entry.Kind)), Is.EqualTo(new[] { ("undoing", "interest"), ("movement", "interest") }));
        Assert.That((await FeedById(database.Channels, feedId)).LastStatementBalance, Is.EqualTo(before - Money.Of(10m, Nzd)));
        await Invariants.Hold(database.Channels, feedId);
    }

    /// <summary>Every column of an entry, as text: two rows are the same when their texts are.</summary>
    private static string Text(StatementEntryRecord entry) =>
        string.Join("|", entry.FeedId, entry.SequenceNumber, entry.EntryId, entry.MadeFrom, entry.Direction, entry.Amount.ToLogText(),
            entry.StatementBalance.ToLogText(), entry.BookingDate, entry.ValueDate, entry.Kind, entry.SourceBackend, entry.SourceId,
            entry.ReturnOf, entry.AppendedAt.ToString("O"));
}
