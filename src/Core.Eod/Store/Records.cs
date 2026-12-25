using MyBank.Primitives;

namespace MyBank.Core.Eod.Store;

/// <summary>One row of <c>core.EodStepBegun</c> (PE3 R12): a step began for a business date. Written once, and never changed: whatever stopped the step afterwards.</summary>
public sealed class EodStepBegunRecord
{
    /// <summary>The step id, which the database gives. The steps of a business date are in its order.</summary>
    public long EodStepId { get; set; }

    public required BusinessDate BusinessDate { get; set; }

    /// <summary>The step name.</summary>
    public required string Step { get; set; }

    /// <summary>Always closing. It is there for the foreign key: a step begins only for a date whose close has started.</summary>
    public string DateState { get; set; } = "closing";

    public required DateTimeOffset BegunAt { get; set; }
}

/// <summary>One row of <c>core.EodStepEnded</c> (PE3 R12): the step ended, with its count. Written once, and never changed.</summary>
public sealed class EodStepEndedRecord
{
    public required long EodStepId { get; set; }

    /// <summary>What the step counted: of the business date, and not of the attempt that ended.</summary>
    public required long Counted { get; set; }

    public required DateTimeOffset EndedAt { get; set; }
}
