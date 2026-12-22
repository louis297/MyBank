using System.Globalization;
using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Backends.Fineract;

/// <summary>Makes a page of the port from an account's journal (CH9 R14 and R20 to R23), with the booking references of its movements (CH4 R40).</summary>
internal sealed class ActivityReading(FineractReads reads, Action<string> warn)
{
    /// <summary>How often one call reads the end of the journal before it gives up on a picture that holds still (R23).</summary>
    private const int MostTries = 3;

    public async Task<ActivityAnswer> After(AccountNumber number, JournalPosition? position, CancellationToken cancellationToken)
    {
        if (await reads.Account(number, cancellationToken) is not { } account)
        {
            return new ActivityAnswer.UnknownAccount();
        }

        var controlAccount = await reads.ControlAccount(account, cancellationToken);
        var after = position;
        for (var attempt = 1; attempt <= MostTries; attempt++)
        {
            var (entries, holds) = await EntriesAfter(account, controlAccount, after, cancellationToken);
            if (!holds)
            {
                Rewind(number, after!);
                after = null;
                (entries, _) = await EntriesAfter(account, controlAccount, after, cancellationToken);
            }

            var end = entries.Count == 0 ? after : new JournalPosition((after?.Place ?? 0) + entries.Count, entries[^1].Id);
            if (end is null && position is not null)
            {
                // A page after a position has a position (CH2 R18 and R40), and an empty journal has none to give.
                throw new UnreachableException($"The intake position {position.ToIntakePosition()} no longer holds, and the journal of the account is empty");
            }

            if (entries.Count == ActivityPage.MaxItems)
            {
                return await Page(account, entries, end, balance: null, cancellationToken);
            }

            // The end of the journal: the balance is read between two looks at it (R23).
            if (await reads.Account(number, cancellationToken) is not { } now)
            {
                return new ActivityAnswer.UnknownAccount();
            }

            switch (await SecondLook(account, controlAccount, end, cancellationToken))
            {
                case EndOfJournal.Same:
                    return await Page(account, entries, end, now.Balance, cancellationToken);

                case EndOfJournal.Grown when entries.Count > 0:
                    return await Page(account, entries, end, balance: null, cancellationToken);

                case EndOfJournal.Gone:
                    Rewind(number, end!);
                    after = null;
                    break;
            }
        }

        throw new UnreachableException($"The activity and the balance did not hold still in {MostTries} tries");
    }

    /// <summary>What the second look of R23 finds at the end of the journal as the page left it.</summary>
    private enum EndOfJournal
    {
        /// <summary>The same entry, and none after it.</summary>
        Same,

        /// <summary>The same entry, and another after it.</summary>
        Grown,

        /// <summary>Another entry, or none: a position there no longer holds (R22).</summary>
        Gone,
    }

    /// <summary>
    /// Says that a position no longer holds (R22). What follows reads the journal from its start: intake passes over
    /// what the feed has, and appends what it lacks.
    /// </summary>
    private void Rewind(AccountNumber number, JournalPosition position) => warn(
        $"The intake position {position.ToIntakePosition()} of the account {number.Text} no longer holds: the entry {position.EntryId.ToString(CultureInfo.InvariantCulture)} is not at the place {position.Place.ToString(CultureInfo.InvariantCulture)} of its journal. The journal is read again from its start.");

    /// <summary>
    /// The page. It is the last exactly when it has the balance. The booking references are read once its entries are
    /// final, since the external id of a transaction never changes (CH4 R40).
    /// </summary>
    private async Task<ActivityAnswer> Page(
        FineractAccount account, IReadOnlyList<JournalEntry> entries, JournalPosition? end, Money? balance, CancellationToken cancellationToken)
    {
        var items = Items(entries);
        for (var at = 0; at < items.Count; at++)
        {
            if (items[at] is Movement movement && JournalItem.BookedTransaction(movement) is { } transaction
                && await reads.BookingReference(account, transaction, cancellationToken) is { } reference)
            {
                items[at] = Movement.Of(
                    movement.Source, movement.Direction, movement.Amount, movement.BookingDate, movement.ValueDate, movement.Kind, reference);
            }
        }

        return new ActivityAnswer.Found(ActivityPage.Of(items, end?.ToIntakePosition(), isLast: balance is not null, balance));
    }

    private async Task<EndOfJournal> SecondLook(FineractAccount account, long controlAccount, JournalPosition? end, CancellationToken cancellationToken)
    {
        if (end is null)
        {
            var first = await reads.Ids(account, controlAccount, offset: 0, limit: 1, cancellationToken);
            return first.Count == 0 ? EndOfJournal.Same : EndOfJournal.Grown;
        }

        var ids = await reads.Ids(account, controlAccount, end.Place - 1, limit: 2, cancellationToken);
        return ids.Count == 0 || ids[0] != end.EntryId ? EndOfJournal.Gone
            : ids.Count == 1 ? EndOfJournal.Same
            : EndOfJournal.Grown;
    }

    /// <summary>
    /// Up to 200 entries after the position, and whether the position holds. The read begins at the entry the position
    /// names, the anchor (R21): with another there, or none, the position does not hold.
    /// </summary>
    private async Task<(IReadOnlyList<JournalEntry> Entries, bool Holds)> EntriesAfter(
        FineractAccount account, long controlAccount, JournalPosition? position, CancellationToken cancellationToken)
    {
        if (position is null)
        {
            return (await reads.Entries(account, controlAccount, offset: 0, ActivityPage.MaxItems, cancellationToken), true);
        }

        var entries = await reads.Entries(account, controlAccount, position.Place - 1, ActivityPage.MaxItems + 1, cancellationToken);
        return entries.Count > 0 && entries[0].Id == position.EntryId ? ([.. entries.Skip(1)], true) : ([], false);
    }

    /// <summary>The items of the entries, in their order. An entry of zero is none, and still has its place (R18).</summary>
    private static List<ActivityItem> Items(IReadOnlyList<JournalEntry> entries) =>
        [.. entries.Select(entry => JournalItem.Of(entry.Id, entry.Json)).OfType<ActivityItem>()];
}
