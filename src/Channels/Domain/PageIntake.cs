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

/// <summary>Why an item cannot be taken in, or a feed stopped (CH2 R39, R40, R42 and R44), as the store writes it.</summary>
public static class Reasons
{
    public const string ItemUnreadable = "itemUnreadable";
    public const string ItemCurrency = "itemCurrency";
    public const string ItemUndoesUnknown = "itemUndoesUnknown";
    public const string ItemUndoesUndoing = "itemUndoesUndoing";
    public const string ItemUndoneTwice = "itemUndoneTwice";
    public const string ItemChanged = "itemChanged";
    public const string ItemBalanceRange = "itemBalanceRange";
    public const string BalanceDiffers = "balanceDiffers";
    public const string BalanceCurrency = "balanceCurrency";
    public const string UnknownAccount = "unknownAccount";
}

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

        // The entries of this page, by their source references, beside those of the store.
        var inPage = new Dictionary<SourceReference, KnownEntry>();
        KnownEntry? Find(SourceReference source) =>
            inPage.TryGetValue(source, out var entry) ? entry : known.TryGetValue(source, out entry) ? entry : null;

        for (var at = 0; at < items.Count; at++)
        {
            if (items[at] is UnreadableItem unreadable)
            {
                return new PageIntakeResult.CannotTakeIn(Reasons.ItemUnreadable, unreadable.Source, unreadable.Reason);
            }

            if (items[at].Source is { } source && Find(source) is { } existing)
            {
                if (SameContent(items[at], existing))
                {
                    continue;
                }

                return new PageIntakeResult.CannotTakeIn(Reasons.ItemChanged, source, null);
            }

            NewEntry entry;
            switch (items[at])
            {
                case Movement movement:
                    if (!movement.Amount.Currency.Equals(feed.Currency))
                    {
                        return new PageIntakeResult.CannotTakeIn(Reasons.ItemCurrency, movement.Source, null);
                    }

                    if (Next(balance, movement.Direction, movement.Amount) is not { } afterMovement)
                    {
                        return new PageIntakeResult.CannotTakeIn(Reasons.ItemBalanceRange, movement.Source, null);
                    }

                    balance = afterMovement;
                    entry = new NewEntry(
                        sequenceNumber + 1, entryIds[at], EntryOrigin.Movement, movement.Direction, movement.Amount, balance,
                        movement.BookingDate, movement.ValueDate, movement.Kind, movement.Source, ReturnOf: null, appendedAt);
                    break;
                case Undoing undoing:
                    var undone = Find(undoing.Undoes);
                    var refusal = undone switch
                    {
                        null => Reasons.ItemUndoesUnknown,
                        { MadeFrom: EntryOrigin.Undoing } => Reasons.ItemUndoesUndoing,
                        { IsUndone: true } => Reasons.ItemUndoneTwice,
                        _ => null,
                    };
                    if (refusal is not null)
                    {
                        return new PageIntakeResult.CannotTakeIn(refusal, undoing.Source, null);
                    }

                    var direction = undone!.Direction == Direction.Credit ? Direction.Debit : Direction.Credit;
                    if (Next(balance, direction, undone.Amount) is not { } afterUndoing)
                    {
                        return new PageIntakeResult.CannotTakeIn(Reasons.ItemBalanceRange, undoing.Source, null);
                    }

                    balance = afterUndoing;
                    entry = new NewEntry(
                        sequenceNumber + 1, entryIds[at], EntryOrigin.Undoing, direction, undone.Amount, balance,
                        undoing.BookingDate, undoing.ValueDate, undone.Kind, undoing.Source, undone.EntryId, appendedAt);
                    inPage[undone.Source] = undone with { IsUndone = true };
                    break;
                default:
                    throw new ArgumentException($"An item of the kind {items[at].GetType().Name} is not activity.", nameof(items));
            }

            sequenceNumber = entry.SequenceNumber;
            entries.Add(entry);
            inPage[entry.Source] = new KnownEntry(
                entry.Source, entry.EntryId, entry.MadeFrom, entry.Direction, entry.Amount, entry.BookingDate, entry.ValueDate,
                entry.Kind, (items[at] as Undoing)?.Undoes, IsUndone: false);
        }

        return new PageIntakeResult.Taken(entries, sequenceNumber, balance);
    }

    /// <summary>The balance after an amount in a direction, or null when it is past what money holds (R39).</summary>
    private static Money? Next(Money balance, Direction direction, Money amount) =>
        Money.TryOf(direction == Direction.Credit ? balance.Amount + amount.Amount : balance.Amount - amount.Amount, balance.Currency, out var next)
            ? next
            : null;

    /// <summary>
    /// Whether an item has the content of the entry that carries its source reference (R38). The content of a movement
    /// is its direction, amount, booking date, value date and kind; of an undoing, the movement it names and its dates.
    /// </summary>
    private static bool SameContent(ActivityItem item, KnownEntry entry) => item switch
    {
        Movement movement => entry.MadeFrom == EntryOrigin.Movement
            && movement.Direction == entry.Direction
            && movement.Amount.Equals(entry.Amount)
            && movement.BookingDate == entry.BookingDate
            && movement.ValueDate == entry.ValueDate
            && movement.Kind == entry.Kind,
        Undoing undoing => entry.MadeFrom == EntryOrigin.Undoing
            && undoing.Undoes.Equals(entry.Undoes)
            && undoing.BookingDate == entry.BookingDate
            && undoing.ValueDate == entry.ValueDate,
        _ => false,
    };
}
