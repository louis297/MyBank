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
    public string Line => Reference + " " + Kind switch
    {
        StepKind.OpenCustomer when Customer!.Kind == CustomerKind.Entity => $"open-customer {Customer.Number} entity {Customer.FullName}",
        StepKind.OpenCustomer => $"open-customer {Customer!.Number} person {Customer.GivenName} {Customer.FamilyName}",
        StepKind.OpenAccount => $"open-account {Account!.Number} {Account.Customer.Number} {Account.Product.ShortName}",
        StepKind.Deposit => $"deposit {Account!.Number} {Amount!.Text} {Amount.Currency.Code}",
        StepKind.Withdrawal => $"withdrawal {Account!.Number} {Amount!.Text} {Amount.Currency.Code}",
        StepKind.Hold => $"hold {Account!.Number} {Amount!.Text} {Amount.Currency.Code}",
        StepKind.Release => $"release {Account!.Number} {HoldReference}",
        _ => $"close {Account!.Number}",
    };
}
