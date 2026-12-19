using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>LG3 R16: the plan of a business date, the ordered list of its steps.</summary>
public sealed class Plan
{
    /// <summary>R17: the most steps a plan can have, as the reference counts them.</summary>
    public const int MostSteps = 99_999;

    public Plan(DateOnly date, IReadOnlyList<Step> steps)
    {
        if (steps.Count > MostSteps)
        {
            throw new ToolingException($"The plan of {DateText(date)} has {steps.Count:N0} steps, more than {MostSteps:N0}.");
        }

        Date = date;
        Steps = steps;
    }

    public DateOnly Date { get; }

    public IReadOnlyList<Step> Steps { get; }

    /// <summary>R18: one line for each step, in order, each ending with a line feed.</summary>
    public string Text => string.Concat(Steps.Select(step => step.Line + "\n"));

    private static string DateText(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>R17: the generator reference of the n-th step of the plan of a date, <c>GEN-&lt;yyyyMMdd&gt;-&lt;nnnnn&gt;</c>.</summary>
    public static string Reference(DateOnly date, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return number <= MostSteps
            ? $"GEN-{date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{number.ToString("D5", CultureInfo.InvariantCulture)}"
            : throw new ToolingException($"The plan of {DateText(date)} would have more than {MostSteps:N0} steps.");
    }
}
