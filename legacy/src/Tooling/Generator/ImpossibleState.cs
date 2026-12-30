using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// MG6 R25, R26: a balance that Fineract's API never makes, for one account: <see cref="DirtyKind.BelowZero"/>, an
/// amount below zero, or <see cref="DirtyKind.Fraction"/>, a digit in the first decimal place beyond those of its
/// currency. Which accounts have one follows from the input and the business date alone.
/// </summary>
public sealed record ImpossibleState(PlannedAccount Account, DirtyKind Kind, decimal Value)
{
    /// <summary>R26: the most that a balance is below zero, in whole units of its currency.</summary>
    private const long MostBelowZero = 500;

    /// <summary>The amount or the fraction, with every decimal place it is written with.</summary>
    public string Text => Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The record of the dirty data list.</summary>
    public DirtyRecord Record => new(Kind, Account.Number.ToString(), Text);

    /// <summary>R26: the impossible states of a bank as at a business date, in the order of the account numbers.</summary>
    public static IReadOnlyList<ImpossibleState> Of(BankInput input, DateOnly date) =>
        input.DirtyData ? Of(input, Generator.Plans(input).TakeWhile(plan => plan.Date <= date)) : [];

    /// <summary>R26: the impossible states of the accounts that these plans of a bank with dirty data open.</summary>
    internal static IReadOnlyList<ImpossibleState> Of(BankInput input, IEnumerable<Plan> plans) =>
    [
        .. plans.SelectMany(plan => plan.Steps)
            .Where(step => step.Kind == StepKind.OpenAccount)
            .Select(step => step.Account!)
            .Where(account => !account.Corporate && account.InUse && account.Fate == Fate.None)
            .Select(account => Of(input, account))
            .OfType<ImpossibleState>()
            .OrderBy(state => state.Account.Number.ToString(), StringComparer.Ordinal),
    ];

    private static ImpossibleState? Of(BankInput input, PlannedAccount account)
    {
        var number = account.Number.ToString();
        var currency = account.Currency;
        Draw Draw(string name) => new(input.Seed, $"{name}/{number}");
        switch (Draw("impossible").Between(1, 100))
        {
            case 1 or 2:
                var amount = new PlanAmount(Draw("below-zero").Between(1, PlanAmount.MinorUnits(currency, MostBelowZero)), currency);
                return new ImpossibleState(account, DirtyKind.BelowZero, -amount.ToDecimal());
            case 3 or 4:
                var digit = (int)Draw("fraction").Between(1, 9);
                return new ImpossibleState(account, DirtyKind.Fraction, new decimal(digit, 0, 0, false, (byte)(currency.DecimalPlaces + 1)));
            default:
                return null;
        }
    }
}
