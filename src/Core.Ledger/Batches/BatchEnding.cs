using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Batches;

/// <summary>What ending a batch gives (MG5 R11).</summary>
public abstract record EndBatchOutcome
{
    private EndBatchOutcome()
    {
    }

    /// <summary>The batch has ended, on this business date: its number loads nothing more.</summary>
    public sealed record Ended(BusinessDate On) : EndBatchOutcome;

    /// <summary>The batch had ended before, on this business date. Nothing is written.</summary>
    public sealed record AlreadyEnded(BusinessDate On) : EndBatchOutcome;

    /// <summary>It is refused. Nothing is written.</summary>
    public sealed record Refused(BatchRefusal Reason) : EndBatchOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : EndBatchOutcome;
}

/// <summary>
/// The use case that ends a batch (MG5 R11; ADR 0010 points 16 and 44). The load asks for it when the core has answered every record of the package as taken on
/// or as there already: by it the load says that the batch is whole, which the core does not know itself.
/// </summary>
public sealed class BatchEnding(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<BatchEnding> logger)
{
    /// <summary>Ends the batch, or finds it ended.</summary>
    /// <param name="number">The batch number.</param>
    /// <param name="package">The package that it was begun with.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public Task<EndBatchOutcome> End(BatchNumber number, PackageName package, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"Not built yet, over {transactions}, {taking}, {time} and {logger}.");
}
