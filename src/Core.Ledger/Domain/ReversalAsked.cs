namespace MyBank.Core.Ledger.Domain;

/// <summary>What a caller gives of a reversal (CL3 R19). It gives no lines, no kind and no date: the posting to reverse has them.</summary>
/// <param name="Reference">The posting reference of the reversal, which is a posting of its own.</param>
/// <param name="Reverses">The posting to reverse.</param>
/// <param name="AskedBy">Who asks.</param>
/// <param name="Narrative">A text for a person, or none.</param>
public sealed record ReversalAsked(PostingReference Reference, PostingId Reverses, AskedBy AskedBy, Narrative? Narrative);
