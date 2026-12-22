using System.Diagnostics.CodeAnalysis;

namespace MyBank.Channels.Domain;

/// <summary>
/// A cursor: a place written as text (CH3 R18). The bytes are the number of the form, which is 1; the feed's id in four
/// bytes and the sequence number in eight, each the highest first; and the characters of the entry id, or nothing for
/// the start. The text is those bytes in the base 64 alphabet for URLs, with no padding. One place has one text.
/// </summary>
public static class Cursor
{
    public static string Write(Place place) => throw new NotImplementedException();

    /// <summary>The place that the text stands for, when it is the text that <see cref="Write"/> gives for one.</summary>
    public static bool TryRead(string text, [NotNullWhen(true)] out Place? place) => throw new NotImplementedException();
}
