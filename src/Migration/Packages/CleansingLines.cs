using System.Globalization;
using System.Text.RegularExpressions;
using MyBank.Migration.Domain;

namespace MyBank.Migration.Packages;

/// <summary>
/// MG9 R15 and R16, in form 2 (MG5 R35): the cleansing report as it is read. The lines are in the order of their table; each <c>named</c> line has what its
/// rule names beside the key; the number of a <c>rule</c> line is that of its <c>named</c> lines; and a <c>sum</c> line is the sum of what they hold.
/// </summary>
internal sealed partial class CleansingLines
{
    private const string FirstLine = "cleansing-report 2";
    private const string None = "none";

    /// <summary>The currencies for which a rule that moves money has a line <c>sum</c>, in their order.</summary>
    private static readonly string[] Currencies = ["NZD", "USD"];

    private static readonly Form[] Forms =
    [
        new("CR1", [Of("currency", IsText)]),
        new("CR2", [Of("currency", IsCurrency), Of("figure", IsAmount), Of("asAt", IsDayOrNone)], Currency: 0, Moved: 1),
        new("CR3", [Of("customerNumber", IsText), Of("currency", IsCurrency), Of("balance", IsAmount)], Currency: 1, Moved: 2),
        new("CR4", [Of("currency", IsText)]),
        new("CR5", [Of("rate", IsAmount), Of("productRate", IsAmount), Of("countedUnder", IsText), Of("takenOnUnder", IsText)]),
        new("CR6", []),
        new("CR7", [Of("currency", IsCurrency), Of("shown", IsAmount), Of("brought", IsAmount), Of("difference", IsAmount)], Currency: 0, Moved: 3),
        new("CR8", [Of("taxNumber", field => field is "held" or None)]),
        new("CR9", []),
        new("CR10", [Of("taxNumber", field => field is None or "fails" or "text")]),
        new("CR11", [Of("others", IsText)], ManyOfTheLast: true),
    ];

    private readonly IReadOnlyList<TextLine> _lines;
    private int _next;

    private CleansingLines(IReadOnlyList<TextLine> lines) => _lines = lines;

    public static CleansingReport Read(IReadOnlyList<TextLine> lines)
    {
        var reading = new CleansingLines(lines);
        if (reading.Next() is var first && first.Text != FirstLine)
        {
            throw first.At.Refused($"it is not {FirstLine}.");
        }

        var rules = Forms.Select(reading.Rule).ToList();
        return reading._next == lines.Count ? new CleansingReport(rules) : throw lines[reading._next].At.Refused("no line of the form stands here.");
    }

    private CleansingRule Rule(Form form)
    {
        var line = Next();
        if (line.Text.Split(' ') is not ["rule", var id, var number] || id != form.Id || !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            throw line.At.Refused($"it is not the line of the rule {form.Id}.");
        }

        var named = new List<NamedRecord>();
        for (var before = (TextLine?)null; _next < _lines.Count && _lines[_next].Text.StartsWith("named ", StringComparison.Ordinal); before = _lines[_next++])
        {
            named.Add(Named(form, _lines[_next], before));
            if (named.Count > 1 && named[^2].Number == named[^1].Number)
            {
                throw _lines[_next].At.Refused("number", "the line before it names the same.");
            }
        }

        return named.Count == count
            ? new CleansingRule(form.Id, named, form.Moved is { } moved ? Sums(form, named, moved) : new Dictionary<string, decimal>())
            : throw line.At.Refused("number", $"it says {count}, and {named.Count} lines follow that name a record.");
    }

    private static NamedRecord Named(Form form, TextLine line, TextLine? before)
    {
        if (line.Text.Split(' ') is not ["named", var id, { Length: > 0 } number, .. var beside] || id != form.Id || !form.Has(beside.Length))
        {
            throw line.At.Refused($"it is no line of the rule {form.Id}.");
        }

        for (var place = 0; place < beside.Length; place++)
        {
            var field = form.Fields[Math.Min(place, form.Fields.Count - 1)];
            if (!field.Is(beside[place]))
            {
                throw line.At.Refused(field.Name, "it is not in the form.");
            }
        }

        return before is null || string.CompareOrdinal(before.Text, line.Text) <= 0
            ? new NamedRecord(Unescaped(number), [.. beside.Select(Unescaped)])
            : throw line.At.Refused("number", "the line is not in the ordinal order of the lines of the rule.");
    }

    private Dictionary<string, decimal> Sums(Form form, IReadOnlyList<NamedRecord> named, int moved)
    {
        var sums = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var currency in Currencies)
        {
            var line = Next();
            if (line.Text.Split(' ') is not ["sum", var id, var its, var amount] || id != form.Id || its != currency)
            {
                throw line.At.Refused($"it is not the sum of the rule {form.Id} in {currency}.");
            }

            var sum = named.Where(record => record.Beside[form.Currency] == currency).Sum(record => AmountOf(record.Beside[moved]));
            sums[currency] = PlainAmount.TryRead(amount, out var said) && said == sum
                ? sum
                : throw line.At.Refused("amount", $"it is not the sum of what the lines of the rule hold in {currency}.");
        }

        return sums;
    }

    private TextLine Next() =>
        _next < _lines.Count ? _lines[_next++] : throw new PackageRefused($"{PackageFile.Cleansing}, line {_lines.Count}: the report ends here, and is not whole.");

    private static decimal AmountOf(string text) => PlainAmount.TryRead(text, out var amount) ? amount.Value : throw new InvalidOperationException("The field was held to be an amount.");

    private static Field Of(string name, Func<string, bool> @is) => new(name, @is);

    private static bool IsText(string field) => field.Length > 0;

    private static bool IsAmount(string field) => PlainAmount.TryRead(field, out _);

    private static bool IsCurrency(string field) => Currencies.Contains(field);

    private static bool IsDayOrNone(string field) => field == None || DateOnly.TryParseExact(field, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    /// <summary>A number as the legacy bank had it: the writer escapes a space and a control character in one, since its fields are separated by a space, and a backslash, since it begins an escape.</summary>
    private static string Unescaped(string number) =>
        Escape().Replace(number, match => ((char)int.Parse(match.ValueSpan[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)).ToString());

    [GeneratedRegex(@"\\u[0-9a-f]{4}", RegexOptions.CultureInvariant)]
    private static partial Regex Escape();

    /// <summary>What a field beside a key is called in a refusal, and which texts it may be.</summary>
    private sealed record Field(string Name, Func<string, bool> Is);

    /// <summary>The form of the lines of one rule.</summary>
    /// <param name="Id">The rule.</param>
    /// <param name="Fields">What stands beside the key.</param>
    /// <param name="Currency">For a rule that moves money: which field is the currency.</param>
    /// <param name="Moved">For a rule that moves money: which field is added up. Null for any other.</param>
    /// <param name="ManyOfTheLast">Whether the last field stands there once or more.</param>
    private sealed record Form(string Id, IReadOnlyList<Field> Fields, int Currency = 0, int? Moved = null, bool ManyOfTheLast = false)
    {
        public bool Has(int count) => ManyOfTheLast ? count >= Fields.Count : count == Fields.Count;
    }
}
