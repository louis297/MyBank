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
    public Task<Posting?> Read(PostingId id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(id);
        return Read(row => row.PostingId == id.Value, cancellationToken);
    }

    /// <summary>The posting under the reference, or null when no posting holds it.</summary>
    public Task<Posting?> Read(PostingReference reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return Read(row => row.PostingReference == reference.Value, cancellationToken);
    }

    /// <summary>The posting with the id, or null when no posting has it, read in the module transaction of its caller.</summary>
    /// <param name="transaction">The module transaction, in which the read is made: it takes no connection of its own.</param>
    /// <param name="id">The posting id.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<Posting?> Read(ModuleTransaction transaction, PostingId id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(id);
        await using var context = transaction.LedgerContext();
        return await Read(context, row => row.PostingId == id.Value, cancellationToken);
    }

    /// <summary>The posting under the reference, or null when no posting holds it, read in the module transaction of its caller.</summary>
    /// <param name="transaction">The module transaction, in which the read is made: it takes no connection of its own.</param>
    /// <param name="reference">The posting reference.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<Posting?> Read(ModuleTransaction transaction, PostingReference reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(reference);
        await using var context = transaction.LedgerContext();
        return await Read(context, row => row.PostingReference == reference.Value, cancellationToken);
    }

    private async Task<Posting?> Read(Expression<Func<PostingRecord, bool>> which, CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return await Read(context, which, cancellationToken);
    }

    private static async Task<Posting?> Read(LedgerDbContext context, Expression<Func<PostingRecord, bool>> which, CancellationToken cancellationToken)
    {
        if (await context.Postings.AsNoTracking().SingleOrDefaultAsync(which, cancellationToken) is not { } row)
        {
            return null;
        }

        var reversal = await context.Postings.AsNoTracking()
            .Where(other => other.ReversesPostingId == row.PostingId)
            .Select(other => (long?)other.PostingId)
            .SingleOrDefaultAsync(cancellationToken);
        return new Posting(
            PostingId.Of(row.PostingId),
            PostingReference.Of(row.PostingReference),
            row.PostingKind,
            row.BookingDate,
            row.ValueDate,
            row.RecordedAt,
            row.AskedBy,
            row.Narrative is { } narrative ? Narrative.Of(narrative) : null,
            row.ReversesPostingId is { } reversed ? PostingId.Of(reversed) : null,
            reversal is { } id ? PostingId.Of(id) : null,
            await context.LinesOf(row.PostingId, cancellationToken));
    }
}
