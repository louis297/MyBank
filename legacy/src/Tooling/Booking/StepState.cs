namespace MyBank.Legacy.Tooling;

/// <summary>LG3 R25: what a look found of a step. A step has exactly one state.</summary>
public enum StepState
{
    /// <summary>Fineract holds the step as the plan gives it: it is sent nothing.</summary>
    AsPlanned,

    /// <summary>Fineract does not hold the step: it is carried out.</summary>
    Missing,

    /// <summary>An account that is missing in part: opened, and not yet approved.</summary>
    Submitted,

    /// <summary>An account that is missing in part: approved, and not yet activated.</summary>
    Approved,

    /// <summary>Fineract does not hold an account or a customer that the plan opened on an earlier business date.</summary>
    NotBookedBefore,

    /// <summary>Fineract holds something under the step's name that is neither missing nor as planned (R27).</summary>
    Different,
}

/// <summary>
/// LG3 R25, R27: the state of a step and, for a different step, the first field that differs, with what the plan
/// gives and what Fineract holds.
/// </summary>
public sealed record StepLook(StepState State, Difference? Difference = null)
{
    public static readonly StepLook AsPlanned = new(StepState.AsPlanned);

    public static readonly StepLook Missing = new(StepState.Missing);

    public static readonly StepLook NotBookedBefore = new(StepState.NotBookedBefore);
}
