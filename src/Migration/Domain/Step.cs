using MyBank.Core.Accounts.Domain;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>The kinds of step that a plan has (LG3 R18; MG6 R20).</summary>
internal enum StepKind
{
    OpenCustomer,
    TaxNumber,
    ChangeRate,
    OpenAccount,
    ApplyAccount,
    Deposit,
    Withdrawal,
    Hold,
    Release,
    Undo,
    Block,
    Close,
    ClosePaid,
    PostInterest,
}

/// <summary>What the legacy bank blocks an account for (MG6 R14).</summary>
internal enum BlockedFor
{
    All,
    Debits,
    Credits,
}

/// <summary>MG8 R16: a step of a plan, with what its kind needs. The name of a customer and a tax number are read over, and not kept.</summary>
internal sealed record Step
{
    public required GeneratorReference Reference { get; init; }

    public required StepKind Kind { get; init; }

    /// <summary>The account of the step, or null when it names none.</summary>
    public AccountNumber? Account { get; init; }

    /// <summary>The amount of a deposit, a withdrawal or a hold.</summary>
    public Money? Amount { get; init; }

    /// <summary>The date of its own of a dated step: before the business date on which it is booked.</summary>
    public BusinessDate? Dated { get; init; }

    /// <summary>The step that a release or an undo names.</summary>
    public GeneratorReference? Names { get; init; }

    public BlockedFor? Blocked { get; init; }

    /// <summary>The business date on which the step is booked: that of its plan.</summary>
    public BusinessDate BookedOn => Reference.Date;

    /// <summary>The date that what the step books is dated.</summary>
    public BusinessDate ValueDate => Dated ?? BookedOn;
}
