namespace MyBank.FineractStandIn;

/// <summary>The type of a GL account, with the id Fineract gives it.</summary>
public enum GlAccountType
{
    Asset = 1,
    Liability,
    Equity,
    Income,
    Expense,
}

/// <summary>A GL account the stand-in holds (LG2 R3).</summary>
public sealed record StandInGlAccount(long Id, string GlCode, string Name, GlAccountType Type);

/// <summary>
/// The GL accounts that a product with cash accounting names, by Fineract's id (LG2 R9): four that the bank uses, and one of
/// each type for what it does not.
/// </summary>
public sealed record ProductAccounting(
    long Settlement, long CustomerDeposits, long InterestExpense, long AssetNotUsed, long LiabilityNotUsed, long IncomeNotUsed, long ExpenseNotUsed)
{
    /// <summary>The nine names of <c>accountingMappings</c>, in Fineract's order, each with its GL account.</summary>
    internal IReadOnlyList<(string Name, long GlAccount)> Mappings =>
    [
        ("savingsReferenceAccount", Settlement),
        ("overdraftPortfolioControl", AssetNotUsed),
        ("incomeFromFeeAccount", IncomeNotUsed),
        ("incomeFromPenaltyAccount", IncomeNotUsed),
        ("incomeFromInterest", IncomeNotUsed),
        ("interestOnSavingsAccount", InterestExpense),
        ("writeOffAccount", ExpenseNotUsed),
        ("savingsControlAccount", CustomerDeposits),
        ("transfersInSuspenseAccount", LiabilityNotUsed),
    ];
}

/// <summary>A tax component of a tax group: its name, its percentage, the GL account it is credited to, and the date from which it holds.</summary>
public sealed record StandInTaxComponent(string Name, decimal Percentage, long CreditAccount, DateOnly StartDate);

/// <summary>A tax group the stand-in holds (LG2 R6).</summary>
public sealed record StandInTaxGroup(long Id, string Name, IReadOnlyList<StandInTaxComponent> Components);

/// <summary>A client identifier: the name of its type, and its key (LG6 R73).</summary>
public sealed record StandInIdentifier(long Id, string Type, string Key);

/// <summary>A customer the stand-in holds: a person, with two names, or an entity, with one.</summary>
public sealed class StandInCustomer
{
    private readonly StandIn _bank;
    private readonly List<StandInIdentifier> _identifiers = [];

    internal StandInCustomer(StandIn bank, long id, string? customerNumber, DateOnly openedOn)
    {
        _bank = bank;
        (Id, CustomerNumber, SubmittedOn, ActivatedOn) = (id, customerNumber, openedOn, openedOn);
    }

    public long Id { get; }

    /// <summary>The customer number, which is the external id in Fineract (LG3 R5), or null for a customer with none.</summary>
    public string? CustomerNumber { get; }

    public string? FirstName { get; init; }

    public string? LastName { get; init; }

    /// <summary>The name of an entity.</summary>
    public string? FullName { get; init; }

    public DateOnly SubmittedOn { get; set; }

    public DateOnly ActivatedOn { get; set; }

    /// <summary>The date it was closed, or null for a customer that is active.</summary>
    public DateOnly? ClosedOn { get; set; }

    public IReadOnlyList<StandInIdentifier> Identifiers
    {
        get
        {
            lock (_bank.Gate)
            {
                return [.. _identifiers];
            }
        }
    }

    public StandInCustomer AddIdentifier(string type, string key)
    {
        lock (_bank.Gate)
        {
            _identifiers.Add(new StandInIdentifier(_bank.NextIdentifierId++, type, key));
            return this;
        }
    }
}
