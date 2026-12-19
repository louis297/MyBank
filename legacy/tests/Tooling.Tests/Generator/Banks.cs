namespace MyBank.Legacy.Tooling.Tests;

/// <summary>
/// LG3, "Test list": "the banks" are the default bank and the input that differs from it in the seed 2 alone, each
/// over its first 60 business dates. Their plans are made once for all tests.
/// </summary>
public static class Banks
{
    public const int Dates = 60;

    public static readonly BankInput Default = BankInput.Default;

    public static readonly BankInput SeedTwo = BankInput.Create(2, new DateOnly(2026, 11, 1), 100)!;

    public static IEnumerable<BankInput> Both => [Default, SeedTwo];

    private static readonly Dictionary<BankInput, IReadOnlyList<Plan>> Made = [];

    /// <summary>The first <see cref="Dates"/> plans of a bank, one after the other.</summary>
    public static IReadOnlyList<Plan> PlansOf(BankInput input)
    {
        lock (Made)
        {
            if (!Made.TryGetValue(input, out var plans))
            {
                plans = [.. Generator.Plans(input).Take(Dates)];
                Made[input] = plans;
            }

            return plans;
        }
    }

    /// <summary>Every step of the first plans of a bank, with its plan's date.</summary>
    public static IEnumerable<(DateOnly Date, Step Step)> StepsOf(BankInput input) =>
        from plan in PlansOf(input)
        from step in plan.Steps
        select (plan.Date, step);

    /// <summary>Every customer the first plans open.</summary>
    public static IEnumerable<PlannedCustomer> CustomersOf(BankInput input) =>
        StepsOf(input).Where(item => item.Step.Kind == StepKind.OpenCustomer).Select(item => item.Step.Customer!);

    /// <summary>Every account the first plans open.</summary>
    public static IEnumerable<PlannedAccount> AccountsOf(BankInput input) =>
        StepsOf(input).Where(item => item.Step.Kind == StepKind.OpenAccount).Select(item => item.Step.Account!);
}
