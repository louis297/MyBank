using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using MyBank.Primitives;

namespace MyBank.Migration.Domain;

/// <summary>
/// The generator reference of a step (LG3 R17): <c>GEN-</c>, the business date whose plan has the step, and the number of the step in that plan, from
/// <c>00001</c>. No two steps of a bank have the same one.
/// </summary>
internal sealed record GeneratorReference
{
    private GeneratorReference(BusinessDate date, int number) => (Date, Number) = (date, number);

    /// <summary>The business date whose plan has the step.</summary>
    public BusinessDate Date { get; }

    public int Number { get; }

    public static bool TryOf(string text, [NotNullWhen(true)] out GeneratorReference? reference)
    {
        reference = null;
        return false;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"GEN-{Date.ToDateOnly():yyyyMMdd}-{Number:D5}");
}
