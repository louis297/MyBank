using MyBank.Core.Ledger.Domain;
using MyBank.Core.Ledger.Store;
using MyBank.Platform;

namespace MyBank.Core.Ledger.Batches;

/// <summary>The read of a batch (MG5 R12). It takes no lock and changes nothing, and is answered whatever the state of the business date.</summary>
public sealed class BatchReading(ModuleContexts<LedgerDbContext> contexts)
{
    /// <summary>The record of the batch, or null when there is no such batch.</summary>
    public async Task<Batch?> Read(BatchNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(number);
        await using var context = contexts.Create();
        return await BatchRows.Read(context, number, cancellationToken);
    }

    /// <summary>The same, in a picture that the caller made.</summary>
    public async Task<Batch?> Read(ModuleTransaction picture, BatchNumber number, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(number);
        await using var context = picture.LedgerContext();
        return await BatchRows.Read(context, number, cancellationToken);
    }
}
