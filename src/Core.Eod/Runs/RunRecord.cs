using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Store;
using MyBank.Core.Ledger.Domain;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Runs;

/// <summary>What a write of the record gave (PE3 R12).</summary>
public abstract record RecordStepOutcome
{
    private RecordStepOutcome()
    {
    }

    /// <summary>The row is written.</summary>
    public sealed record Recorded : RecordStepOutcome;

    /// <summary>The row was there before, and stays as it is.</summary>
    public sealed record AlreadyRecorded : RecordStepOutcome;

    /// <summary>The business date is not closing. Nothing is written.</summary>
    public sealed record NotClosing(NotClosingReason Reason) : RecordStepOutcome;

    /// <summary>The store did not grant its locks. Nothing is written.</summary>
    public sealed record TryAgainLater : RecordStepOutcome;
}

/// <summary>
/// The record of the runs (PE3 R12): for each business date and each step, that it began and that it ended, each written once, in a module
/// transaction of its own that takes the closing date and writes nothing else. Nothing but Core.Eod reads or writes it.
/// </summary>
public sealed class RunRecord
{
    private readonly ModuleTransactions _transactions;
    private readonly ModuleContexts<EodDbContext> _contexts;
    private readonly TimeProvider _time;

    public RunRecord(ModuleTransactions transactions, ModuleContexts<EodDbContext> contexts, TimeProvider time) => (_transactions, _contexts, _time) = (transactions, contexts, time);

    /// <summary>The steps that have ended for the business date, read in one statement.</summary>
    public Task<IReadOnlySet<StepName>> EndedFor(BusinessDate date, CancellationToken cancellationToken) => throw new NotImplementedException();

    /// <summary>Records that the step began for the business date, unless the record says so already.</summary>
    public Task<RecordStepOutcome> Begin(BusinessDate date, StepName step, CancellationToken cancellationToken) => throw new NotImplementedException();

    /// <summary>Records that the step, which began for the business date, ended with its count, unless the record says so already.</summary>
    public Task<RecordStepOutcome> End(BusinessDate date, StepName step, StepCount count, CancellationToken cancellationToken) => throw new NotImplementedException();
}
