namespace MyBank.Legacy.Tooling;

/// <summary>LG3, "Rules": what a step does.</summary>
public enum StepKind
{
    OpenCustomer,
    OpenAccount,
    Deposit,
    Withdrawal,
    Hold,
    Release,
    Close,
}

/// <summary>
/// LG3 R16 to R18: one thing the generator does on one business date. Its kind needs a customer, or an account and,
/// for a transaction, an amount. A release names its hold by the hold's reference, and carries the hold's amount.
/// </summary>
public sealed record Step(
    string Reference,
    StepKind Kind,
    PlannedCustomer? Customer,
    PlannedAccount? Account,
    PlanAmount? Amount,
    string? HoldReference)
{
    /// <summary>R18: the step's line of the text of a plan, without its line feed.</summary>
    public string Line => string.Empty;
}
