using System.Diagnostics.Metrics;
using Microsoft.Extensions.Logging;
using MyBank.Core.Eod.Domain;
using MyBank.Core.Eod.Steps;
using MyBank.Core.Ledger;
using MyBank.Core.Ledger.BusinessDates;
using MyBank.Core.Ledger.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Runs;

/// <summary>
/// A run of EOD for a business date (PE3 R13): the start of its close, each step of the list that has not ended for it, and the finish, which it
/// asks for only when it has seen of every step that it ended, and that no other build left a step of the date halfway (R11). A run that stopped
/// at any place is taken up by the next run of the same date at the first step that has not ended (R14): a run reads where it stands from the
/// history and the record, and keeps nothing in memory.
/// </summary>
public sealed class EodRunning
{
    /// <summary>The counter of the steps that ended.</summary>
    public const string StepsCounter = "mybank.core.eod.steps";

    /// <summary>The counter of the failures of steps.</summary>
    public const string FailuresCounter = "mybank.core.eod.step_failures";

    /// <summary>The attribute that names the step.</summary>
    public const string StepAttribute = "step";

    private readonly BusinessDateClosing _closing;
    private readonly RunRecord _record;
    private readonly EodSteps _steps;
    private readonly ILogger<EodRunning> _logger;
    private readonly Counter<long> _ended;
    private readonly Counter<long> _failures;

    public EodRunning(BusinessDateClosing closing, RunRecord record, EodSteps steps, IMeterFactory meters, ILogger<EodRunning> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);
        (_closing, _record, _steps, _logger) = (closing, record, steps, logger);
        var meter = meters.Create(LedgerMeter.Name);
        _ended = meter.CreateCounter<long>(StepsCounter, description: "Steps of EOD that ended for a business date.");
        _failures = meter.CreateCounter<long>(FailuresCounter, description: "Failures of steps of EOD.");
    }

    /// <summary>Makes the run of the business date, or goes on with it.</summary>
    /// <param name="date">The business date.</param>
    /// <param name="stopAsked">Is cancelled when the host is asked to stop.</param>
    /// <param name="cancellationToken">Cuts off what is under way.</param>
    public async Task<EodRunOutcome> Run(BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        switch (await _closing.Start(date, cancellationToken))
        {
            case StartCloseOutcome.Started or StartCloseOutcome.AlreadyClosing:
                break;
            case StartCloseOutcome.AlreadyClosed:
                return new EodRunOutcome.AlreadyClosed();
            case StartCloseOutcome.NotTheBusinessDate not:
                return new EodRunOutcome.NotTheBusinessDate(not.BusinessDate);
            case StartCloseOutcome.NotDue:
                return new EodRunOutcome.NotDue();
            case StartCloseOutcome.NoBusinessDate:
                return new EodRunOutcome.NoBusinessDate();
            default:
                return NotNow(date);
        }

        var record = await _record.Of(date, cancellationToken);
        if (InTheWay(date, record) is { } atTheStart)
        {
            return atTheStart;
        }

        var ended = record.Where(step => step.HasEnded).Select(step => step.Step).ToHashSet();
        while (StepOrder.Next(_steps.Names, ended) is { } next)
        {
            if (stopAsked.IsCancellationRequested)
            {
                return new EodRunOutcome.Stopped(next, StoppedReason.StopAsked);
            }

            if (await Take(_steps.List.Single(step => step.Name == next), date, stopAsked, cancellationToken) is { } stopped)
            {
                return stopped;
            }

            ended.Add(next);
        }

        // Another build may have been at work meanwhile, without the EOD lock.
        if (InTheWay(date, await _record.Of(date, cancellationToken)) is { } beforeTheFinish)
        {
            return beforeTheFinish;
        }

        return await _closing.Finish(date, cancellationToken) switch
        {
            FinishCloseOutcome.Closed closed => new EodRunOutcome.Closed(closed.BusinessDate),
            FinishCloseOutcome.AlreadyClosed => new EodRunOutcome.AlreadyClosed(),
            FinishCloseOutcome.TryAgainLater => NotNow(date),
            var other => throw new InvalidOperationException($"The close of {date} had started, and its finish gave {other}."),
        };
    }

    /// <summary>
    /// What the run answers when its step list does not go with the record of the date (R11), or null when it does. The entry is the alert, as
    /// that of a step that fails is.
    /// </summary>
    private EodRunOutcome.Stopped? InTheWay(BusinessDate date, IReadOnlyList<BegunStep> record)
    {
        switch (StepOrder.InTheWay(_steps.Names, record))
        {
            case null:
                return null;
            case { IsInTheList: false, Step: var step }:
                _logger.LogError(
                    "The run of the business date {BusinessDate} does not go on: the step {Step} began for it, has not ended, and is not in the step list of this build. " +
                    "The date stays closing until a build that has the step has ended it.", date, step);
                return new EodRunOutcome.Stopped(step, StoppedReason.RecordDiffers);
            case { Step: var step }:
                _logger.LogError(
                    "The run of the business date {BusinessDate} does not go on: the step {Step} is in the step list of this build before a step that began for the date, " +
                    "and did not begin before that one. The date stays closing until a build whose step list goes with the record closes it.", date, step);
                return new EodRunOutcome.Stopped(step, StoppedReason.RecordDiffers);
        }
    }

    /// <summary>Takes one step for the date, from the row that says that it began to the row that says that it ended. Null when it ended, and what the run answers when it did not.</summary>
    private async Task<EodRunOutcome?> Take(IEodStep step, BusinessDate date, CancellationToken stopAsked, CancellationToken cancellationToken)
    {
        switch (await _record.Begin(date, step.Name, cancellationToken))
        {
            case RecordStepOutcome.Recorded:
                _logger.LogInformation("The step {Step} of the business date {BusinessDate} has begun.", step.Name, date);
                break;
            case RecordStepOutcome.AlreadyRecorded:
                _logger.LogInformation("The step {Step} of the business date {BusinessDate} is taken up again.", step.Name, date);
                break;
            case var other:
                return NotRecorded(step.Name, date, other);
        }

        StepOutcome outcome;
        try
        {
            outcome = await step.Run(date, stopAsked, cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // The entry is the alert (R15). Nothing passes over the step: the date stays closing until it has ended.
            _logger.LogError(
                error, "The step {Step} of the business date {BusinessDate} failed. The date stays closing, and the next tick takes the step up again.", step.Name, date);
            _failures.Add(1, OfStep(step.Name));
            return new EodRunOutcome.Stopped(step.Name, StoppedReason.Failed);
        }

        if (outcome is StepOutcome.StopAsked)
        {
            return new EodRunOutcome.Stopped(step.Name, StoppedReason.StopAsked);
        }

        if (outcome is StepOutcome.DateClosed)
        {
            _logger.LogInformation("The step {Step} found the business date {BusinessDate} closed. Another run has closed it, and this one ends.", step.Name, date);
            return new EodRunOutcome.AlreadyClosed();
        }

        if (outcome is not StepOutcome.Ended { Count: var count })
        {
            return NotNow(step.Name, date);
        }

        switch (await _record.End(date, step.Name, count, cancellationToken))
        {
            case RecordStepOutcome.Recorded:
                _logger.LogInformation("The step {Step} of the business date {BusinessDate} has ended, with the count {Count}.", step.Name, date, count);
                _ended.Add(1, OfStep(step.Name));
                return null;
            case RecordStepOutcome.AlreadyRecorded:
                return null;
            case var other:
                return NotRecorded(step.Name, date, other);
        }
    }

    /// <summary>What the run answers when a write of the record was refused: another run has finished the date, or the store did not grant its locks.</summary>
    private EodRunOutcome NotRecorded(StepName step, BusinessDate date, RecordStepOutcome outcome) => outcome switch
    {
        RecordStepOutcome.NotClosing { Reason: NotClosingReason.Closed } => new EodRunOutcome.AlreadyClosed(),
        RecordStepOutcome.TryAgainLater => NotNow(step, date),
        _ => throw new InvalidOperationException($"The close of {date} had started, and the record of its step {step} gave {outcome}."),
    };

    private EodRunOutcome NotNow(StepName step, BusinessDate date)
    {
        _logger.LogWarning("The step {Step} of the business date {BusinessDate} was told to try again later. The next tick takes it up again.", step, date);
        return new EodRunOutcome.Stopped(step, StoppedReason.TryAgainLater);
    }

    private static KeyValuePair<string, object?> OfStep(StepName step) => new(StepAttribute, step.Value);

    private EodRunOutcome NotNow(BusinessDate date)
    {
        _logger.LogWarning("The business date {BusinessDate} could not be closed now: the store did not grant its locks three times.", date);
        return new EodRunOutcome.TryAgainLater();
    }
}
