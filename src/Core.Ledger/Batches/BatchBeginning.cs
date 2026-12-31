using Microsoft.Extensions.Logging;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Ledger.Batches;

/// <summary>What beginning a batch gives (MG5 R10).</summary>
public abstract record BeginBatchOutcome
{
    private BeginBatchOutcome()
    {
    }

    /// <summary>The batch is begun, on this business date. Nothing of it was there before.</summary>
    public sealed record Begun(BusinessDate On) : BeginBatchOutcome;

    /// <summary>The batch was begun before with the same package, on this business date, and has not ended. Nothing is written, and it may go on.</summary>
    public sealed record AlreadyBegun(BusinessDate On) : BeginBatchOutcome;

    /// <summary>It is refused. Nothing is written.</summary>
    public sealed record Refused(BatchRefusal Reason) : BeginBatchOutcome;

    /// <summary>The core is not taking business, or the store did not grant its locks. The same may be asked again.</summary>
    public sealed record TryAgainLater : BeginBatchOutcome;
}

/// <summary>
/// The use case that begins a batch (MG5 R10; ADR 0010 points 42 to 44): the first thing that a load writes. By the record a batch number that has ended is
/// refused, a load that stopped goes on with the same package, and the same batch number with another package is refused. The takings on do not read it.
/// </summary>
public sealed class BatchBeginning(ModuleTransactions transactions, BusinessDateTaking taking, TimeProvider time, ILogger<BatchBeginning> logger)
{
    /// <summary>Begins the batch, or finds it begun.</summary>
    /// <param name="number">The batch number.</param>
    /// <param name="package">The package that brings the batch.</param>
    /// <param name="asAt">The day at whose close everything that the package brings was true.</param>
    /// <param name="askedBy">Who asks.</param>
    /// <param name="cancellationToken">Ends the use case.</param>
    public Task<BeginBatchOutcome> Begin(BatchNumber number, PackageName package, BusinessDate asAt, AskedBy askedBy, CancellationToken cancellationToken) =>
        throw new NotImplementedException($"Not built yet, over {transactions}, {taking}, {time} and {logger}.");
}
