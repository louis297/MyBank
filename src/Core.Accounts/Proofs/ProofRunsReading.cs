using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Domain;
using MyBank.Core.Accounts.Store;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Proofs;

/// <summary>A proof run with the request id under which it was asked for.</summary>
public sealed record RequestedProofRun(RequestId Request, ProofRun Run);

/// <summary>A page of the proof runs (PE3 R21).</summary>
/// <param name="Runs">The proof runs, in the order of their ids.</param>
/// <param name="More">Whether the core has one with a higher id than the last of the page.</param>
public sealed record ProofRunPage(IReadOnlyList<RequestedProofRun> Runs, bool More);

/// <summary>
/// The read of the proof runs, in pages (PE3 R21). It is one statement, takes no lock and changes nothing, and is answered whatever the state of
/// the business date.
/// </summary>
public sealed class ProofRunsReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>How many proof runs are given at most.</summary>
    private const int AtMost = 100;

    /// <summary>The proof runs with a higher id than the one given.</summary>
    /// <param name="after">The proof run id to read after, or 0 to read from the first.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    public async Task<ProofRunPage> Read(long after, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(after);
        await using var context = contexts.Create();

        // One more than a page holds says whether there are more.
        var rows = await context.ProofRuns.AsNoTracking().Where(row => row.ProofRunId > after).OrderBy(row => row.ProofRunId).Take(AtMost + 1).ToListAsync(cancellationToken);
        return new ProofRunPage([.. rows.Take(AtMost).Select(row => new RequestedProofRun(RequestId.Of(row.RequestId), row.ProofRun()))], rows.Count > AtMost);
    }
}
