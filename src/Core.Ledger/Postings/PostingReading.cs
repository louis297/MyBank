using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Postings;

/// <summary>A posting as it is read (CL3 R21). All of it but the posting that reverses it is the same whenever it is read.</summary>
/// <param name="Id">The id that the core gave it.</param>
/// <param name="Reference">The reference that its caller gave it.</param>
/// <param name="Kind">What it says it is.</param>
/// <param name="BookingDate">The business date on which it was recorded.</param>
/// <param name="ValueDate">The date from which it counts.</param>
/// <param name="RecordedAt">The system time at which it was recorded.</param>
/// <param name="AskedBy">The name of who asked for it.</param>
/// <param name="Narrative">A text for a person, when it has one.</param>
/// <param name="Reverses">The posting that it reverses, when it is a reversal.</param>
/// <param name="ReversedBy">The posting that reverses it, when one does.</param>
/// <param name="Lines">Its lines, in the order of their places.</param>
public sealed record Posting(
    PostingId Id,
    PostingReference Reference,
    PostingKind Kind,
    BusinessDate BookingDate,
    BusinessDate ValueDate,
    DateTimeOffset RecordedAt,
    string AskedBy,
    Narrative? Narrative,
    PostingId? Reverses,
    PostingId? ReversedBy,
    IReadOnlyList<PostingLine> Lines);

/// <summary>The reads of a posting (CL3 R21). They take no lock and change nothing.</summary>
public sealed class PostingReading(ModuleContexts<LedgerDbContext> contexts)
{
    /// <summary>The posting with the id, or null when no posting has it.</summary>
    public Task<Posting?> Read(PostingId id, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{contexts}");

    /// <summary>The posting under the reference, or null when no posting holds it.</summary>
    public Task<Posting?> Read(PostingReference reference, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{contexts}");

    private Task<Posting?> Read(Expression<Func<PostingRecord, bool>> which, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"{contexts}");
}
