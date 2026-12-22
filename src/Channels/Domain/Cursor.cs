using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace MyBank.Channels.Domain;

/// <summary>
/// A cursor: a place written as text (CH3 R18). The bytes are the number of the form, which is 1; the feed's id in four
/// bytes and the sequence number in eight, each the highest first; and the characters of the entry id, or nothing for
/// the start. The text is those bytes in the base 64 alphabet for URLs, with no padding. One place has one text.
/// </summary>
public static class Cursor
{
    private const byte Form = 1;
    private const int HeadLength = 1 + sizeof(int) + sizeof(long);
    private const int MaxBytes = HeadLength + Place.EntryIdMaxLength;

    public static string Write(Place place)
    {
        var entryId = place.EntryId ?? string.Empty;
        Span<byte> bytes = stackalloc byte[HeadLength + entryId.Length];
        bytes[0] = Form;
        BinaryPrimitives.WriteInt32BigEndian(bytes[1..], place.FeedId);
        BinaryPrimitives.WriteInt64BigEndian(bytes[(1 + sizeof(int))..], place.SequenceNumber);
        Encoding.ASCII.GetBytes(entryId, bytes[HeadLength..]);
        return Base64Url.EncodeToString(bytes);
    }

    /// <summary>The place that the text stands for, when it is the text that <see cref="Write"/> gives for one.</summary>
    public static bool TryRead(string text, [NotNullWhen(true)] out Place? place)
    {
        place = PlaceOf(text);

        // Text with padding, with white space, or with bits that base 64 does not use can decode to the bytes of a good
        // cursor. It is not the text that the place is written as.
        if (place is not null && !string.Equals(Write(place), text, StringComparison.Ordinal))
        {
            place = null;
        }

        return place is not null;
    }

    private static Place? PlaceOf(string text)
    {
        if (text.Length > Base64Url.GetEncodedLength(MaxBytes))
        {
            return null;
        }

        Span<byte> buffer = stackalloc byte[Base64Url.GetMaxDecodedLength(text.Length)];
        if (Base64Url.DecodeFromChars(text, buffer, out _, out var written) != OperationStatus.Done || written < HeadLength || buffer[0] != Form)
        {
            return null;
        }

        var bytes = buffer[..written];
        var feedId = BinaryPrimitives.ReadInt32BigEndian(bytes[1..]);
        var sequenceNumber = BinaryPrimitives.ReadInt64BigEndian(bytes[(1 + sizeof(int))..]);
        if (written == HeadLength)
        {
            return sequenceNumber == 0 ? Place.Start(feedId) : null;
        }

        var entryId = Encoding.Latin1.GetString(bytes[HeadLength..]);
        return sequenceNumber >= 1 && Place.IsEntryId(entryId) ? Place.After(feedId, sequenceNumber, entryId) : null;
    }
}
