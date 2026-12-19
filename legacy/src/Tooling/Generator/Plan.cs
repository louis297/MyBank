namespace MyBank.Legacy.Tooling;

/// <summary>LG3 R16: the plan of a business date, the ordered list of its steps.</summary>
public sealed class Plan(DateOnly date, IReadOnlyList<Step> steps)
{
    public DateOnly Date { get; } = date;

    public IReadOnlyList<Step> Steps { get; } = steps;
}
