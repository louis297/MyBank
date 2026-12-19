namespace MyBank.Legacy.Tooling;

/// <summary>LG3 R25: what a look found of a step.</summary>
public enum StepState
{
    /// <summary>Fineract holds the step as the plan gives it: it is sent nothing.</summary>
    AsPlanned,

    /// <summary>Fineract does not hold the step: it is carried out.</summary>
    Missing,
}
