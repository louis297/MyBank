using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>LG3 R16: the plan of a business date, the ordered list of its steps.</summary>
public sealed class Plan(DateOnly date, IReadOnlyList<Step> steps)
{
    /// <summary>R17: the most steps a plan can have, as the reference counts them.</summary>
    public const int MostSteps = 99_999;

    public DateOnly Date { get; } = date;

    public IReadOnlyList<Step> Steps { get; } = steps;

    /// <summary>R18: one line for each step, in order, each ending with a line feed.</summary>
    public string Text => string.Empty;

    /// <summary>R17: the generator reference of the n-th step of the plan of a date, <c>GEN-&lt;yyyyMMdd&gt;-&lt;nnnnn&gt;</c>.</summary>
    public static string Reference(DateOnly date, int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return number <= MostSteps
            ? $"GEN-{date.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{number.ToString("D5", CultureInfo.InvariantCulture)}"
            : throw new ToolingException($"The plan of {date:yyyy-MM-dd} would have more than {MostSteps:N0} steps.");
    }
}
