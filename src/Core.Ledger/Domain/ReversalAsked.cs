namespace MyBank.Core.Ledger.Domain;

/// <summary>What a caller gives of a reversal (CL3 R19, CL7 R5). It gives no lines, no kind and no date: the posting to reverse has them.</summary>
/// <param name="Reference">The posting reference of the reversal, which is a posting of its own.</param>
/// <param name="Reverses">The posting to reverse.</param>
/// <param name="AskedBy">Who asks.</param>
/// <param name="Narrative">A text for a person, or none.</param>
public sealed record ReversalAsked(PostingReference Reference, PostingId Reverses, AskedBy AskedBy, Narrative? Narrative)
{
    private readonly IReadOnlyDictionary<int, LineNumber> _lineNumbers = new Dictionary<int, LineNumber>();

    /// <summary>
    /// The line number that each line of the reversal takes which names an account, by the place of the line, from 1. There is none for
    /// the reversal of a posting none of whose lines names an account. Only Core.Accounts can give one.
    /// </summary>
    public IReadOnlyDictionary<int, LineNumber> LineNumbers
    {
        get => _lineNumbers;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _lineNumbers = value.Keys.All(place => place >= 1) ? value : throw new ArgumentException("A place is 1 or above.", nameof(value));
        }
    }
}
