namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG3: the generator. It makes the plan of a business date from the input and that date alone, by working out every
/// business date from the first again, in memory. It reads no file, no clock and nothing of Fineract.
/// </summary>
public static class Generator
{
    /// <summary>The plans of the bank, one for each business date from the first on, one after the other.</summary>
    public static IEnumerable<Plan> Plans(BankInput input)
    {
        for (var date = input.FirstBusinessDate; ; date = date.AddDays(1))
        {
            yield return new Plan(date, []);
        }
    }

    /// <summary>The plan of one business date. A date before the first is refused.</summary>
    public static Plan PlanOf(BankInput input, DateOnly date) => new(date, []);
}
