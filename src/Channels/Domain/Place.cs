namespace MyBank.Channels.Domain;

/// <summary>
/// A place in one feed (CH3, "Rules"): just after one entry, whose sequence number and entry id it has, or the start,
/// which is before the first entry and has the number 0 and no entry id.
/// </summary>
public sealed record Place
{
    public const int EntryIdMaxLength = 35;

    private Place(int feedId, long sequenceNumber, string? entryId)
    {
        FeedId = feedId;
        SequenceNumber = sequenceNumber;
        EntryId = entryId;
    }

    public int FeedId { get; }

    public long SequenceNumber { get; }

    public string? EntryId { get; }

    public bool IsStart => EntryId is null;

    public static Place Start(int feedId) => new(feedId, 0, null);

    public static Place After(int feedId, long sequenceNumber, string entryId)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequenceNumber, 1);
        return IsEntryId(entryId)
            ? new Place(feedId, sequenceNumber, entryId)
            : throw new ArgumentException("An entry id is 1 to 35 characters, each a letter, a digit or a hyphen.", nameof(entryId));
    }

    /// <summary>The form of an id (ADR 0006 point 50).</summary>
    public static bool IsEntryId(string text) =>
        text.Length is >= 1 and <= EntryIdMaxLength && text.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');
}
