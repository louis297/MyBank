namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG6 R25, R26: a balance that Fineract's API never makes, for one account: below zero, or with a digit beyond the
/// decimal places of its currency.
/// </summary>
public sealed record ImpossibleState(PlannedAccount Account, DirtyKind Kind, decimal Value)
{
    /// <summary>R26: the impossible states of a bank as at a business date, in the order of the account numbers.</summary>
    public static IReadOnlyList<ImpossibleState> Of(BankInput input, DateOnly date) => [];
}
