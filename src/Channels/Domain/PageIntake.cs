using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>What a statement entry was made from (CH2, "The fields of a statement entry").</summary>
public enum EntryOrigin
{
    Movement,
    Undoing,
}

/// <summary>The feed as a page is taken into it: its account, its currency, its last sequence number and its last balance.</summary>
public sealed record FeedState(AccountNumber Account, Currency Currency, long LastSequenceNumber, Money LastBalance);

/// <summary>
/// An entry of the feed that the page names by a source reference (CH2 R37 and R38): what it was made from, its content,
/// for an entry made from an undoing the source reference of the movement it undid, and for an entry made from a
/// movement the booking reference it carried, if any (CH4 R34), and whether an entry made from an undoing returns it: one
/// made from a movement undoes nothing (CH5 R31).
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
    BookingReference? BookingReference,
    SourceReference? Undoes,
    bool IsUndone);

/// <summary>
/// The booking references that the page's movements carry (CH4 R43 to R45): for each, what the payments module knows of
/// the booking, or no such key when it does not know it; and those of them that an entry of any feed carries already. And
/// for each booking that one of them returns, the entry of this feed that carries it, or no such key (CH5 R29).
/// </summary>
public sealed record PageBookings(
    IReadOnlyDictionary<BookingReference, KnownBooking> Known, IReadOnlySet<BookingReference> OnAnEntry, IReadOnlyDictionary<BookingReference, ReturnedEntry> Returned)
{
    /// <summary>For a page whose movements carry none.</summary>
    public static readonly PageBookings None = new(new Dictionary<BookingReference, KnownBooking>(), new HashSet<BookingReference>(), new Dictionary<BookingReference, ReturnedEntry>());
}

/// <summary>An entry of the feed that carries a booking which another booking returns: its entry id and its direction (CH5 R29 and R30).</summary>
public sealed record ReturnedEntry(string EntryId, Direction Direction);

/// <summary>What an entry carries of the payment behind it (CH4 R44), copied from what the payments module knew when it was appended.</summary>
public sealed record EntryPayment(BookingReference BookingReference, string? EndToEndId, Counterparty Counterparty, string? Reference);

/// <summary>An entry to append (CH2 R29 to R31, R36 and R37; CH4 R44; CH5 R29).</summary>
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
    EntryPayment? Payment,
    ReturnReason? ReturnReason,
    DateTimeOffset AppendedAt);

/// <summary>Why an item cannot be taken in, or a feed stopped (CH2 R39, R40, R42 and R44; CH4 R45; CH5 R30), as the store writes it.</summary>
public static class Reasons
{
    public const string ItemUnreadable = "itemUnreadable";
    public const string ItemCurrency = "itemCurrency";
    public const string ItemUndoesUnknown = "itemUndoesUnknown";
    public const string ItemUndoesUndoing = "itemUndoesUndoing";
    public const string ItemUndoneTwice = "itemUndoneTwice";
    public const string ItemChanged = "itemChanged";
    public const string ItemBalanceRange = "itemBalanceRange";
    public const string ItemBookingUnknown = "itemBookingUnknown";
    public const string ItemBookingDiffers = "itemBookingDiffers";
    public const string ItemBookingTwice = "itemBookingTwice";
    public const string ItemReturnsUnknown = "itemReturnsUnknown";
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
    /// <param name="feed">The feed's account, currency, last sequence number and last balance.</param>
    /// <param name="items">The page's items, in its order.</param>
    /// <param name="known">For every source reference the page names, the entry of the feed that carries it, if there is one.</param>
    /// <param name="bookings">What is known of the booking references that the page's movements carry.</param>
    /// <param name="entryIds">A new entry id for each item, in the same order.</param>
    /// <param name="appendedAt">The system time, the same for every entry of the page.</param>
    public static PageIntakeResult TakeIn(
        FeedState feed,
        IReadOnlyList<ActivityItem> items,
        IReadOnlyDictionary<SourceReference, KnownEntry> known,
        PageBookings bookings,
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

        // The booking references of this page's entries, and the entries that carry them, beside those of the store.
        var bookingsInPage = new Dictionary<BookingReference, ReturnedEntry>();
        ReturnedEntry? Carrying(BookingReference booking) =>
            bookingsInPage.TryGetValue(booking, out var entry) ? entry : bookings.Returned.GetValueOrDefault(booking);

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

                    EntryPayment? payment = null;
                    ReturnedEntry? returned = null;
                    ReturnReason? returnReason = null;
                    if (movement.BookingReference is { } reference)
                    {
                        if (Refusal(feed, movement, bookings.Known.GetValueOrDefault(reference), bookings.OnAnEntry.Contains(reference) || bookingsInPage.ContainsKey(reference)) is { } bookingRefusal)
                        {
                            return new PageIntakeResult.CannotTakeIn(bookingRefusal, movement.Source, null);
                        }

                        var booking = bookings.Known[reference];
                        if (booking.Returns is { } returns)
                        {
                            // CH5 R29 and R30: the entry that carries what this one returns is there already, and is of the other direction.
                            returned = Carrying(returns);
                            returnReason = booking.ReturnReason;
                            if (returned is null || returned.Direction == movement.Direction)
                            {
                                return new PageIntakeResult.CannotTakeIn(Reasons.ItemReturnsUnknown, movement.Source, null);
                            }
                        }

                        payment = new EntryPayment(reference, booking.EndToEndId, booking.Counterparty, booking.Reference);
                        bookingsInPage.Add(reference, new ReturnedEntry(entryIds[at], movement.Direction));
                    }

                    if (Next(balance, movement.Direction, movement.Amount) is not { } afterMovement)
                    {
                        return new PageIntakeResult.CannotTakeIn(Reasons.ItemBalanceRange, movement.Source, null);
                    }

                    balance = afterMovement;
                    entry = new NewEntry(
                        sequenceNumber + 1, entryIds[at], EntryOrigin.Movement, movement.Direction, movement.Amount, balance,
                        movement.BookingDate, movement.ValueDate, movement.Kind, movement.Source, returned?.EntryId, payment, returnReason, appendedAt);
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
                        undoing.BookingDate, undoing.ValueDate, undone.Kind, undoing.Source, undone.EntryId, Payment: null, ReturnReason: null, appendedAt);
                    inPage[undone.Source] = undone with { IsUndone = true };
                    break;
                default:
                    throw new ArgumentException($"An item of the kind {items[at].GetType().Name} is not activity.", nameof(items));
            }

            sequenceNumber = entry.SequenceNumber;
            entries.Add(entry);
            inPage[entry.Source] = new KnownEntry(
                entry.Source, entry.EntryId, entry.MadeFrom, entry.Direction, entry.Amount, entry.BookingDate, entry.ValueDate,
                entry.Kind, entry.Payment?.BookingReference, (items[at] as Undoing)?.Undoes, IsUndone: false);
        }

        return new PageIntakeResult.Taken(entries, sequenceNumber, balance);
    }

    /// <summary>
    /// Why a movement that carries a booking reference cannot be taken in (CH4 R45), or null: the payments module does
    /// not know the booking, or knows it for another account, direction or amount, or an entry carries it already.
    /// </summary>
    private static string? Refusal(FeedState feed, Movement movement, KnownBooking? booking, bool onAnEntry) =>
        booking is null ? Reasons.ItemBookingUnknown
        : booking.Account != feed.Account || booking.Direction != movement.Direction || booking.Amount != movement.Amount ? Reasons.ItemBookingDiffers
        : onAnEntry ? Reasons.ItemBookingTwice
        : null;

    /// <summary>The balance after an amount in a direction, or null when it is past what money holds (R39).</summary>
    private static Money? Next(Money balance, Direction direction, Money amount) =>
        Money.TryOf(direction == Direction.Credit ? balance.Amount + amount.Amount : balance.Amount - amount.Amount, balance.Currency, out var next)
            ? next
            : null;

    /// <summary>
    /// Whether an item has the content of the entry that carries its source reference (R38). The content of a movement
    /// is its direction, amount, booking date, value date, kind and booking reference; of an undoing, the movement it
    /// names and its dates.
    /// </summary>
    private static bool SameContent(ActivityItem item, KnownEntry entry) => item switch
    {
        Movement movement => entry.MadeFrom == EntryOrigin.Movement
            && movement.Direction == entry.Direction
            && movement.Amount.Equals(entry.Amount)
            && movement.BookingDate == entry.BookingDate
            && movement.ValueDate == entry.ValueDate
            && movement.Kind == entry.Kind
            && movement.BookingReference == entry.BookingReference,
        Undoing undoing => entry.MadeFrom == EntryOrigin.Undoing
            && undoing.Undoes.Equals(entry.Undoes)
            && undoing.BookingDate == entry.BookingDate
            && undoing.ValueDate == entry.ValueDate,
        _ => false,
    };
}
