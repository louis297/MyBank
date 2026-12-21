using MyBank.Backends.Port.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>What a statement entry was made from (CH2, "The fields of a statement entry").</summary>
public enum EntryOrigin
{
    Movement,
    Undoing,
}

/// <summary>The feed as a page is taken into it: its currency, its last sequence number and its last balance.</summary>
public sealed record FeedState(Currency Currency, long LastSequenceNumber, Money LastBalance);

/// <summary>
/// An entry of the feed that the page names by a source reference (CH2 R37 and R38): what it was made from, its content,
/// for an entry made from an undoing the source reference of the movement it undid, and for an entry made from a
/// movement whether the feed has undone it.
/// </summary>
public sealed record KnownEntry(
    SourceReference Source,
    string EntryId,
    EntryOrigin MadeFrom,
    Direction Direction,
    Money Amount,
    BusinessDate BookingDate,
    BusinessDate ValueDate,
    MovementKind Kind,
    SourceReference? Undoes,
    bool IsUndone);

/// <summary>An entry to append (CH2 R29 to R31, R36 and R37).</summary>
public sealed record NewEntry(
    long SequenceNumber,
    string EntryId,
    EntryOrigin MadeFrom,
    Direction Direction,
    Money Amount,
    Money StatementBalance,
    BusinessDate BookingDate,
    BusinessDate ValueDate,
    MovementKind Kind,
    SourceReference Source,
    string? ReturnOf,
    DateTimeOffset AppendedAt);

/// <summary>What taking a page in gives back.</summary>
public abstract record PageIntakeResult
{
    private PageIntakeResult()
    {
    }

    /// <summary>The entries to append, and the feed's new last sequence number and last balance.</summary>
    public sealed record Taken(IReadOnlyList<NewEntry> Entries, long LastSequenceNumber, Money LastBalance) : PageIntakeResult;

    /// <summary>The first item that cannot be taken in (R39): the reason, its source reference, and the adapter's text.</summary>
    public sealed record CannotTakeIn(string Reason, SourceReference? Source, string? Text) : PageIntakeResult;
}

/// <summary>
/// The calculation of taking a page in (CH2 R35 to R39): each item, in the page's order, becomes an entry, or the page
/// stops at the first item that cannot be taken in. It is given values and gives values back.
/// </summary>
public static class PageIntake
{
    /// <param name="feed">The feed's currency, last sequence number and last balance.</param>
    /// <param name="items">The page's items, in its order.</param>
    /// <param name="known">For every source reference the page names, the entry of the feed that carries it, if there is one.</param>
    /// <param name="entryIds">A new entry id for each item, in the same order.</param>
    /// <param name="appendedAt">The system time, the same for every entry of the page.</param>
    public static PageIntakeResult TakeIn(
        FeedState feed,
        IReadOnlyList<ActivityItem> items,
        IReadOnlyDictionary<SourceReference, KnownEntry> known,
        IReadOnlyList<string> entryIds,
        DateTimeOffset appendedAt)
    {
        var entries = new List<NewEntry>();
        var sequenceNumber = feed.LastSequenceNumber;
        var balance = feed.LastBalance;
        for (var at = 0; at < items.Count; at++)
        {
            switch (items[at])
            {
                case Movement movement:
                    balance = movement.Direction == Direction.Credit ? balance + movement.Amount : balance - movement.Amount;
                    sequenceNumber++;
                    entries.Add(new NewEntry(
                        sequenceNumber, entryIds[at], EntryOrigin.Movement, movement.Direction, movement.Amount, balance,
                        movement.BookingDate, movement.ValueDate, movement.Kind, movement.Source, ReturnOf: null, appendedAt));
                    break;
                default:
                    throw new NotImplementedException();
            }
        }

        return new PageIntakeResult.Taken(entries, sequenceNumber, balance);
    }
}
