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
    private const int Digits = 5;

    private GeneratorReference(BusinessDate date, int number) => (Date, Number) = (date, number);

    /// <summary>The business date whose plan has the step.</summary>
    public BusinessDate Date { get; }

    public int Number { get; }

    /// <summary>The reference that a text is, or false when it is none.</summary>
    public static bool TryOf(string text, [NotNullWhen(true)] out GeneratorReference? reference)
    {
        reference = text.Split('-') is ["GEN", var day, { Length: Digits } digits]
            && DateOnly.TryParseExact(day, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number > 0
                ? new GeneratorReference(BusinessDate.FromDateOnly(date), number)
                : null;
        return reference is not null;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"GEN-{Date.ToDateOnly():yyyyMMdd}-{Number:D5}");
}
