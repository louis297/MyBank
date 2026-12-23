using MyBank.Channels.Store;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// The invariants of the channel store (CH2, test list of R29 to R31), asserted after every test of intake that
/// appends: sequence numbers from 1 with no gap; each statement balance is the one before it plus or less the
/// entry's amount; the feed's row holds the number and the balance of its last entry; no entry id twice in the store;
/// no source reference twice in a feed; and what follows of a feed's statement days, when it has any (CH8 R16).
/// </summary>
internal static class Invariants
{
    public static async Task Hold(string connectionString, int feedId)
    {
        var entries = await StoreFixture.Entries(connectionString, feedId);
        var feed = await StoreFixture.FeedById(connectionString, feedId);

        Assert.That(entries.Select(entry => entry.SequenceNumber), Is.EqualTo(Enumerable.Range(1, entries.Count).Select(n => (long)n)), "sequence numbers from 1 with no gap");
        var balance = MyBank.Primitives.Money.Zero(feed.Currency);
        foreach (var entry in entries)
        {
            balance = entry.Direction == "credit" ? balance + entry.Amount : balance - entry.Amount;
            Assert.That(entry.StatementBalance, Is.EqualTo(balance), $"the statement balance of entry {entry.SequenceNumber}");
        }

        Assert.That(feed.LastSequenceNumber, Is.EqualTo((long)entries.Count), "the feed's last sequence number");
        Assert.That(feed.LastStatementBalance, Is.EqualTo(balance), "the feed's last balance");
        Assert.That(entries.Select(entry => (entry.SourceBackend, entry.SourceId)), Is.Unique, "no source reference twice in the feed");

        await using var context = StoreFixture.Contexts(connectionString).Create();
        Assert.That(context.StatementEntries.GroupBy(entry => entry.EntryId).Count(group => group.Count() > 1), Is.Zero, "no entry id twice in the store");
        HoldDays(await StoreFixture.StatementDays(connectionString, feedId), entries, feed);
    }

    /// <summary>
    /// CH8 R16: a feed's days follow each other with no gap, from the start of the feed and from zero; each begins where
    /// the one before it ended; a closing balance is that of the entry it is cut at; no entry is in a day before its
    /// booking date; and the last cut is not above the serving limit.
    /// </summary>
    private static void HoldDays(IReadOnlyList<StatementDayRecord> days, IReadOnlyList<StatementEntryRecord> entries, FeedRecord feed)
    {
        var (cut, balance) = (0L, MyBank.Primitives.Money.Zero(feed.Currency));
        foreach (var (day, index) in days.Select((day, index) => (day, index)))
        {
            Assert.That(day.StatementDate, Is.EqualTo(days[0].StatementDate.AddDays(index)), "no gap between the days");
            Assert.That((day.AfterSequenceNumber, day.OpeningBalance), Is.EqualTo((cut, balance)), $"the day of {day.StatementDate} begins where the one before it ended");
            (cut, balance) = (day.LastSequenceNumber, day.ClosingBalance);
            Assert.That(balance, Is.EqualTo(cut == 0 ? MyBank.Primitives.Money.Zero(feed.Currency) : entries[(int)cut - 1].StatementBalance), $"the closing balance of {day.StatementDate}");
            Assert.That(
                entries.Skip((int)day.AfterSequenceNumber).Take((int)(cut - day.AfterSequenceNumber)).Where(entry => entry.BookingDate > day.StatementDate),
                Is.Empty, $"no entry of {day.StatementDate} is booked after it");
        }

        Assert.That(cut, Is.AtMost(feed.ServingLimit), "a statement holds only entries that the feed serves");
        if (days.Count > 0)
        {
            Assert.That(feed.NextStatementDate, Is.EqualTo(days[^1].StatementDate.AddDays(1)), "the next statement date follows the last day");
        }
    }
}
