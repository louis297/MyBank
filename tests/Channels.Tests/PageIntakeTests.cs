using MyBank.Backends.Port.Domain;
using MyBank.Channels.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Tests;

/// <summary>CH2 R29 to R31, R35 and R36: the domain code of taking a page in, with values.</summary>
public class PageIntakeTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 22, 9, 30, 0, TimeSpan.Zero);
    private static readonly AccountNumber Account = AccountNumber.Of("99-0001-0000002-000");
    private static readonly BusinessDate Booked = BusinessDate.Of(2026, 12, 6);
    private static readonly BusinessDate Valued = BusinessDate.Of(2026, 12, 3);

    [Test]
    public void Three_movements_become_three_entries_numbered_from_1_with_their_statement_balances()
    {
        var nzd = Currency.FromCode("NZD");
        ActivityItem[] items = [Move("1", Direction.Credit, 100m, nzd), Move("2", Direction.Debit, 30m, nzd), Move("3", Direction.Credit, 5.50m, nzd)];

        var taken = Take(new FeedState(Account, nzd, 0, Money.Zero(nzd)), items);

        Assert.That(taken.Entries.Select(entry => entry.SequenceNumber), Is.EqualTo(new long[] { 1, 2, 3 }));
        Assert.That(taken.Entries.Select(entry => entry.StatementBalance), Is.EqualTo(new[] { Money.Of(100m, nzd), Money.Of(70m, nzd), Money.Of(75.50m, nzd) }));
        Assert.That(taken.LastSequenceNumber, Is.EqualTo(3));
        Assert.That(taken.LastBalance, Is.EqualTo(Money.Of(75.50m, nzd)));
        var second = taken.Entries[1];
        Assert.That(second.Direction, Is.EqualTo(Direction.Debit));
        Assert.That(second.Amount, Is.EqualTo(Money.Of(30m, nzd)));
        Assert.That(second.BookingDate, Is.EqualTo(Booked));
        Assert.That(second.ValueDate, Is.EqualTo(Valued));
        Assert.That(second.Kind, Is.EqualTo(MovementKind.Ordinary));
        Assert.That(second.Source, Is.EqualTo(Source("2")));
        Assert.That(second.MadeFrom, Is.EqualTo(EntryOrigin.Movement));
        Assert.That(second.ReturnOf, Is.Null);
        Assert.That(taken.Entries.Select(entry => entry.EntryId), Is.EqualTo(new[] { "id0", "id1", "id2" }));
        Assert.That(taken.Entries.Select(entry => entry.AppendedAt), Has.All.EqualTo(At));
    }

    [Test]
    public void A_debit_past_the_balance_gives_a_negative_statement_balance()
    {
        var nzd = Currency.FromCode("NZD");

        var taken = Take(new FeedState(Account, nzd, 3, Money.Of(75.50m, nzd)), [Move("4", Direction.Debit, 100m, nzd)]);

        Assert.That(taken.Entries.Single().SequenceNumber, Is.EqualTo(4));
        Assert.That(taken.Entries.Single().StatementBalance, Is.EqualTo(Money.Of(-24.50m, nzd)));
    }

    [TestCase("JPY", "1050", "1", "1050", "1051")]
    [TestCase("KWD", "1.234", "0.001", "1.234", "1.235")]
    public void A_currency_with_another_minor_unit_keeps_its_amounts(string code, string first, string second, string firstBalance, string secondBalance)
    {
        var currency = Currency.FromCode(code);
        ActivityItem[] items = [Move("1", Direction.Credit, Number(first), currency), Move("2", Direction.Credit, Number(second), currency)];

        var taken = Take(new FeedState(Account, currency, 0, Money.Zero(currency)), items);

        Assert.That(taken.Entries.Select(entry => entry.StatementBalance), Is.EqualTo(new[] { Money.Of(Number(firstBalance), currency), Money.Of(Number(secondBalance), currency) }));
    }

    [TestCase(MovementKind.Interest)]
    [TestCase(MovementKind.Tax)]
    public void A_movement_of_a_kind_gives_an_entry_of_that_kind(MovementKind kind)
    {
        var nzd = Currency.FromCode("NZD");

        var taken = Take(new FeedState(Account, nzd, 0, Money.Zero(nzd)), [Move("1", Direction.Credit, 38m, nzd, kind)]);

        Assert.That(taken.Entries.Single().Kind, Is.EqualTo(kind));
    }

    [Test]
    public void An_empty_page_appends_nothing_and_keeps_the_feed_as_it_was()
    {
        var nzd = Currency.FromCode("NZD");

        var taken = Take(new FeedState(Account, nzd, 3, Money.Of(75.50m, nzd)), []);

        Assert.That(taken.Entries, Is.Empty);
        Assert.That(taken.LastSequenceNumber, Is.EqualTo(3));
        Assert.That(taken.LastBalance, Is.EqualTo(Money.Of(75.50m, nzd)));
    }

    internal static SourceReference Source(string id) => SourceReference.Of("canned", id);

    internal static Movement Move(string id, Direction direction, decimal amount, Currency currency, MovementKind kind = MovementKind.Ordinary) =>
        Movement.Of(Source(id), direction, Money.Of(amount, currency), Booked, Valued, kind);

    internal static PageIntakeResult.Taken Take(FeedState feed, IReadOnlyList<ActivityItem> items, IReadOnlyDictionary<SourceReference, KnownEntry>? known = null) =>
        (PageIntakeResult.Taken)PageIntake.TakeIn(feed, items, known ?? new Dictionary<SourceReference, KnownEntry>(), PageBookings.None, Ids(items.Count), At);

    internal static string[] Ids(int count) => [.. Enumerable.Range(0, count).Select(n => $"id{n}")];

    private static decimal Number(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
