using MyBank.Core.Eod.Domain;
using MyBank.Primitives;

namespace MyBank.Core.Eod.Runs;

/// <summary>What a run of EOD for a business date gave (PE3 R13).</summary>
public abstract record EodRunOutcome
{
    private EodRunOutcome()
    {
    }

    /// <summary>Every step has ended for the date, this run finished its close, and the date after it is the business date.</summary>
    public sealed record Closed(BusinessDate BusinessDate) : EodRunOutcome;

    /// <summary>The date is before the business date, or another run has closed it meanwhile.</summary>
    public sealed record AlreadyClosed : EodRunOutcome;

    /// <summary>The date is after the business date, which is given.</summary>
    public sealed record NotTheBusinessDate(BusinessDate BusinessDate) : EodRunOutcome;

    /// <summary>The core is on the real calendar, and the business date is not due.</summary>
    public sealed record NotDue : EodRunOutcome;

    public sealed record NoBusinessDate : EodRunOutcome;

    /// <summary>The store did not grant the locks of the start or of the finish. The next run of the date goes on from what the store holds.</summary>
    public sealed record TryAgainLater : EodRunOutcome;

    /// <summary>The run stopped at a step. The date is closing, and its next run goes on at that step.</summary>
    public sealed record Stopped(StepName Step, StoppedReason Reason) : EodRunOutcome;
}

/// <summary>Why a run stopped at a step.</summary>
public enum StoppedReason
{
    /// <summary>The host was asked to stop.</summary>
    StopAsked,

    /// <summary>The step, or a write of the record, was told "try again later".</summary>
    TryAgainLater,

    /// <summary>The step threw.</summary>
    Failed,

    /// <summary>The step list does not go with what began for the date: another build was at work on it (R11). No step is run, and the step is the one that is in the way.</summary>
    RecordDiffers,
}
