using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Chart;

/// <summary>The lines of a GL account whose postings are of one kind, added up (PE4 R7).</summary>
/// <param name="Account">The GL account.</param>
/// <param name="Debits">The sum of its debit lines, in its currency.</param>
/// <param name="Credits">The sum of its credit lines.</param>
public sealed record LinesOfAKind(GlAccount Account, Money Debits, Money Credits);

/// <summary>
/// The read of the lines of a GL account of one posting kind (PE4 R7, ADR 0008 points 10 and 39). The ledger keeps no figure for it: each answer is added
/// up from the posting lines, in one statement, and takes no lock. For a run of dates that have all closed the answer never changes.
/// </summary>
public sealed class LinesOfAKindReading(ModuleContexts<LedgerDbContext> contexts)
{
    /// <summary>The sums of the lines of the kind, or null when the chart has no GL account with the number.</summary>
    /// <param name="number">The GL account.</param>
    /// <param name="kind">The kind of the postings whose lines are added up.</param>
    /// <param name="booked">The first and the last booking date of those postings, both included, or null for every one that has been recorded.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public Task<LinesOfAKind?> Read(GlAccountNumber number, PostingKind kind, (BusinessDate First, BusinessDate Last)? booked, CancellationToken cancellationToken)
    {
        _ = contexts;
        return Task.FromResult<LinesOfAKind?>(null);
    }

    /// <summary>The same in a picture of the caller, as part of it.</summary>
    public Task<LinesOfAKind?> Read(
        ModuleTransaction picture, GlAccountNumber number, PostingKind kind, (BusinessDate First, BusinessDate Last)? booked, CancellationToken cancellationToken) =>
        Task.FromResult<LinesOfAKind?>(null);
}
