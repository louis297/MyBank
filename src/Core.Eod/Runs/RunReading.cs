using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Platform;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Runs;

/// <summary>Where the run of a business date stands (PE3 R22).</summary>
public enum RunState
{
    /// <summary>The date is open.</summary>
    NotBegun,

    /// <summary>The date is closing.</summary>
    UnderWay,

    /// <summary>The date is closed.</summary>
    Ended,
}

/// <summary>Where a step of a run stands.</summary>
public enum StepState
{
    NotBegun,
    Begun,
    Ended,
}

/// <summary>A step of a run as the record has it.</summary>
/// <param name="Step">Its name.</param>
/// <param name="State">Where it stands.</param>
/// <param name="BegunAt">The system time at which it began, when it has.</param>
/// <param name="EndedAt">The system time at which it ended, when it has.</param>
/// <param name="Count">What it counted, when it has ended.</param>
public sealed record StepReport(StepName Step, StepState State, DateTimeOffset? BegunAt, DateTimeOffset? EndedAt, StepCount? Count);

/// <summary>The run of one business date (PE3 R22).</summary>
/// <param name="Date">The date.</param>
/// <param name="State">Where the run stands.</param>
/// <param name="ClosingSince">The system time at which the close of the date started, when it has.</param>
/// <param name="ClosedAt">The system time at which the date was closed, when it is.</param>
/// <param name="Steps">The steps that began, in that order, and then, for a date that is closing, those of the list that have not.</param>
public sealed record RunReport(BusinessDate Date, RunState State, DateTimeOffset? ClosingSince, DateTimeOffset? ClosedAt, IReadOnlyList<StepReport> Steps);

/// <summary>
/// The read of a run (PE3 R22). It reads the state of the date and the record of its steps in one picture, takes no lock, waits for no run and
/// changes nothing.
/// </summary>
public sealed class RunReading
{
    private readonly ModuleTransactions _transactions;
    private readonly BusinessDateReading _dates;
    private readonly EodSteps _steps;

    public RunReading(ModuleTransactions transactions, BusinessDateReading dates, EodSteps steps) => (_transactions, _dates, _steps) = (transactions, dates, steps);

    /// <summary>The run of a business date, or null when the core neither has the date nor has had it.</summary>
    public Task<RunReport?> Read(BusinessDate date, CancellationToken cancellationToken) => throw new NotImplementedException();
}
