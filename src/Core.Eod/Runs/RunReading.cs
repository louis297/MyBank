using Microsoft.EntityFrameworkCore;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Eod.Store;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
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
public sealed class RunReading(ModuleTransactions transactions, BusinessDateReading dates, EodSteps steps)
{
    /// <summary>The run of a business date, or null when the core neither has the date nor has had it.</summary>
    public Task<RunReport?> Read(BusinessDate date, CancellationToken cancellationToken) =>
        transactions.Picture((picture, token) => Read(picture, date, token), cancellationToken);

    /// <summary>
    /// Where the run of a date that is closing stands: at the step that began, has not ended and is not in the list, when there is one, since another build began it and
    /// this one cannot go on; and otherwise at the first step of the list that has not ended. It is null when only the finish is left.
    /// </summary>
    public StepReport? StandsAt(RunReport run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.Steps.FirstOrDefault(step => step.State == StepState.Begun && !steps.Names.Contains(step.Step)) is { } unknown)
        {
            return unknown;
        }

        var next = StepOrder.Next(steps.Names, run.Steps.Where(step => step.State == StepState.Ended).Select(step => step.Step).ToHashSet());
        return next is null ? null : run.Steps.Single(step => step.Step == next);
    }

    private async Task<RunReport?> Read(ModuleTransaction picture, BusinessDate date, CancellationToken cancellationToken)
    {
        if (await dates.Read(picture, date, cancellationToken) is not { } its)
        {
            return null;
        }

        await using var context = picture.EodContext();
        var rows = await context.StepsBegun.AsNoTracking()
            .Where(begun => begun.BusinessDate == date)
            .OrderBy(begun => begun.EodStepId)
            .Select(begun => new { Begun = begun, Ended = context.StepsEnded.SingleOrDefault(ended => ended.EodStepId == begun.EodStepId) })
            .ToListAsync(cancellationToken);
        var recorded = rows.Select(row => row.Ended is { } ended
            ? new StepReport(StepName.Of(row.Begun.Step), StepState.Ended, row.Begun.BegunAt, ended.EndedAt, StepCount.Of(ended.Counted))
            : new StepReport(StepName.Of(row.Begun.Step), StepState.Begun, row.Begun.BegunAt, null, null)).ToList();

        // The list of today says nothing of a date that has closed: its run took the steps of the list as it was then.
        var toCome = its.State == BusinessDateState.Closing ? steps.Names.Except(recorded.Select(step => step.Step)) : [];
        return new RunReport(
            date, StateOf(its.State), its.ClosingSince, its.ClosedAt, [.. recorded, .. toCome.Select(name => new StepReport(name, StepState.NotBegun, null, null, null))]);
    }

    private static RunState StateOf(BusinessDateState state) => state switch
    {
        BusinessDateState.Open => RunState.NotBegun,
        BusinessDateState.Closing => RunState.UnderWay,
        BusinessDateState.Closed => RunState.Ended,
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "No such state of a business date."),
    };
}
