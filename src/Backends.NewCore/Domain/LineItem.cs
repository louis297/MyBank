using System.Globalization;
using MyBank.Backends.Port.Domain;
using MyBank.Core.Ledger.Domain;

namespace MyBank.Backends.NewCore.Domain;

/// <summary>
/// What a posting line of an account becomes on the port (MG1 R10 to R14): a line of a reversal an undoing, and any other a movement, of the kind and the
/// direction that its posting kind and its side say, or an unreadable item. An item is made from one line and from nothing else.
/// </summary>
internal static class LineItem
{
    /// <summary>The name of the backend in every source reference (R4).</summary>
    public const string Backend = "newcore";

    /// <summary>The item of the line. No line is left out.</summary>
    public static ActivityItem Of(AccountLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var source = Source(line.PostingId, line.Place);

        // A reversal has the lines of the posting that it reverses at the same places (ADR 0008 point 21).
        if (line.Reverses is { } reversed)
        {
            return Undoing.Of(source, Source(reversed, line.Place), line.BookingDate, line.ValueDate);
        }

        return KindOf(line.Kind) is { } kind
            ? Movement.Of(source, DirectionOf(line.Side), line.Amount, line.BookingDate, line.ValueDate, kind, BookingReferenceOf(line.Reference))
            : new UnreadableItem($"The line {source.Id} is of a posting of the kind {line.Kind}, which the new-core adapter does not know.", source);
    }

    /// <summary>
    /// The kind of the movement that a line of a posting of the kind is, or null for a kind that the adapter does not know. The balance that an account was taken
    /// on with is an ordinary movement (MG3 R28).
    /// </summary>
    private static MovementKind? KindOf(PostingKind kind) => kind switch
    {
        PostingKind.Movement => MovementKind.Ordinary,
        PostingKind.Interest => MovementKind.Interest,
        PostingKind.Tax => MovementKind.Tax,
        PostingKind.Opening => MovementKind.Ordinary,
        _ => null,
    };

    /// <summary>The booking reference that the posting reference is, or null: only a booking that the bank asked for has one in that form (R11).</summary>
    private static BookingReference? BookingReferenceOf(PostingReference reference) => BookingReference.TryOf(reference.Value, out var booking) ? booking : null;

    private static Direction DirectionOf(Side side) => side == Side.Credit ? Direction.Credit : Direction.Debit;

    /// <summary>The source reference of a line: its posting id and its place in the posting, which name it for good.</summary>
    private static SourceReference Source(PostingId posting, int place) =>
        SourceReference.Of(Backend, string.Create(CultureInfo.InvariantCulture, $"{posting}.{place}"));
}
