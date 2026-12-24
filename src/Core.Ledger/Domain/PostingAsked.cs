using MyBank.Primitives;

namespace MyBank.Core.Ledger.Domain;

/// <summary>What a caller gives of a posting (CL3 R11, CL4 R2). It gives no booking date, which is the business date that the ledger takes.</summary>
/// <param name="Reference">The posting reference, by which the posting can be asked for again.</param>
/// <param name="Kind">What the posting says it is.</param>
/// <param name="ValueDate">The date from which the posting counts, or none: it then counts from its booking date.</param>
/// <param name="AskedBy">Who asks.</param>
/// <param name="Narrative">A text for a person, or none.</param>
/// <param name="Lines">The lines, in the order of their places. How many there are is for the ledger to judge.</param>
public sealed record PostingAsked(
    PostingReference Reference, PostingKind Kind, BusinessDate? ValueDate, AskedBy AskedBy, Narrative? Narrative, IReadOnlyList<PostingLine> Lines);
