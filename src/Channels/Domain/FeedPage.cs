using MyBank.Backends.Port.Domain;
using MyBank.Payments.Domain;
using MyBank.Primitives;

namespace MyBank.Channels.Domain;

/// <summary>
/// A statement entry as a page gives it (CH3 R4), with its place in the feed and the balance there, and what it carries of
/// the payment behind it (CH4 R46, CH5 R32).
/// </summary>
public sealed record ServedEntry(
    long SequenceNumber,
    string EntryId,
    Direction Direction,
    Money Amount,
    Money StatementBalance,
    BusinessDate BookingDate,
    BusinessDate ValueDate,
    MovementKind Kind,
    string? EndToEndId,
    Counterparty? Counterparty,
    string? Reference,
    string? ReturnOf,
    string? ReturnReason);

/// <summary>
/// One page of a feed (CH3 R20 and R21): its entries, the place after the last of them, the statement balance at that
/// place, and whether an entry after it could have been given.
/// </summary>
public sealed record FeedPage(IReadOnlyList<ServedEntry> Entries, Place After, Money StatementBalance, bool HasMore)
{
    /// <summary>
    /// The page of a request at a place: from the feed's serving limit, the statement balance at the place, and the
    /// entries that the store gave after it, in the order of their sequence numbers and none above the serving limit.
    /// </summary>
    public static FeedPage Of(long servingLimit, Place place, Money balanceAtPlace, IReadOnlyList<ServedEntry> entries) =>
        entries.Count == 0
            ? new FeedPage([], place, balanceAtPlace, HasMore: false)
            : new FeedPage(
                entries,
                Place.After(place.FeedId, entries[^1].SequenceNumber, entries[^1].EntryId),
                entries[^1].StatementBalance,
                HasMore: entries[^1].SequenceNumber < servingLimit);
}
