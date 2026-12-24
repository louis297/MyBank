using Microsoft.EntityFrameworkCore;
using MyBank.Core.Accounts.Store;
using MyBank.Platform;

namespace MyBank.Core.Accounts.Proofs;

/// <summary>The read of the last proof run (CL6 R12). It takes no lock and changes nothing, and is answered whatever the state of the business date.</summary>
public sealed class LastProofRunReading(ModuleContexts<AccountsDbContext> contexts)
{
    /// <summary>The proof run with the highest proof run id, or null when the core has none.</summary>
    public async Task<ProofRun?> Read(CancellationToken cancellationToken)
    {
        await using var context = contexts.Create();
        return (await context.ProofRuns.AsNoTracking().OrderByDescending(row => row.ProofRunId).FirstOrDefaultAsync(cancellationToken))?.ProofRun();
    }
}
