using MyBank.Backends.Port.Domain;

namespace MyBank.Channels.Tests.Support;

/// <summary>
/// The invariants of the channel store (CH2, test list of R29 to R31), asserted after every test of intake that
/// appends: sequence numbers from 1 with no gap; each statement balance is the one before it plus or less the
/// entry's amount; the feed's row holds the number and the balance of its last entry; no entry id twice in the store;
/// no source reference twice in a feed.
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
    }
}
