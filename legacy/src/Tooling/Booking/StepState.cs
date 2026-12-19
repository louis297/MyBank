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
}
