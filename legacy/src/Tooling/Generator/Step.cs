using System.Globalization;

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
    TaxNumber,
    ApplyAccount,
    Block,
    ClosePaid,
    PostInterest,
    Undo,
    ChangeRate,
}

/// <summary>
/// LG3 R16 to R18: one thing the generator does on one business date. Its kind needs a customer, or an account and,
/// for a transaction, an amount. A release names its hold by the hold's reference, and carries the hold's amount. What
/// MG6 adds to a step stands in a property of its own.
/// </summary>
public sealed record Step(
    string Reference,
    StepKind Kind,
    PlannedCustomer? Customer,
    PlannedAccount? Account,
    PlanAmount? Amount,
    string? HoldReference)
{
    /// <summary>MG6 R9: the date the step carries, earlier than the business date it is booked on; null for a step that is not dated.</summary>
    public DateOnly? Dated { get; init; }

    /// <summary>MG6 R8: the text of the tax number that a step of its kind gives its customer.</summary>
    public string? TaxNumber { get; init; }

    /// <summary>MG6 R14: what a step that blocks its account keeps from it.</summary>
    public AccountBlock? Block { get; init; }

    /// <summary>MG6 R16: the deposit or the withdrawal of an earlier plan that a step undoes.</summary>
    public Step? Undoes { get; init; }

    /// <summary>MG6 R10: the product whose rate a step changes, and the rate it then has, in percent a year.</summary>
    public (Product Product, decimal Rate)? NewRate { get; init; }

    /// <summary>MG6 R23: the date the step has in Fineract: its own when it is dated, and that of its plan otherwise.</summary>
    public DateOnly DateIn(DateOnly plan) => Dated ?? plan;

    /// <summary>R18, MG6 R20: the step's line of the text of a plan, without its line feed. A dated step ends with its date.</summary>
    public string Line => Reference + " " + Words + (Dated is { } dated ? " dated " + dated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : string.Empty);

    private string Words => Kind switch
    {
        StepKind.OpenCustomer when Customer!.Kind == CustomerKind.Entity => $"open-customer {Customer.Number} entity {Customer.FullName}",
        StepKind.OpenCustomer => $"open-customer {Customer!.Number} person {Customer.GivenName} {Customer.FamilyName}",
        StepKind.OpenAccount => $"open-account {Account!.Number} {Account.Customer.Number} {Account.Product.ShortName}",
        StepKind.Deposit => $"deposit {Account!.Number} {Amount!.Text} {Amount.Currency.Code}",
        StepKind.Withdrawal => $"withdrawal {Account!.Number} {Amount!.Text} {Amount.Currency.Code}",
        StepKind.Hold => $"hold {Account!.Number} {Amount!.Text} {Amount.Currency.Code}",
        StepKind.Release => $"release {Account!.Number} {HoldReference}",
        StepKind.TaxNumber => $"tax-number {Customer!.Number} {TaxNumber}",
        StepKind.Close => $"close {Account!.Number}",
        StepKind.ApplyAccount => $"apply-account {Account!.Number} {Account.Customer.Number} {Account.Product.ShortName}",
        StepKind.Block => $"block {Account!.Number} {Block!.Word}",
        StepKind.ClosePaid => $"close-paid {Account!.Number}",
        StepKind.PostInterest => $"post-interest {Account!.Number}",
        StepKind.ChangeRate => $"change-rate {NewRate!.Value.Product.ShortName} {NewRate.Value.Rate.ToString(CultureInfo.InvariantCulture)}",
        StepKind.Undo => $"undo {Account!.Number} {Undoes!.Reference}",
        _ => throw new InvalidOperationException($"A plan has no step {Kind}."),
    };
}
