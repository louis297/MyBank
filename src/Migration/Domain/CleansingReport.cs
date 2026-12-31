namespace MyBank.Migration.Domain;

/// <summary>MG9 R15 and MG5 R35: what the cleansing rules did, as the cleansing report of a package says it: the eleven rules, in the order of their numbers.</summary>
internal sealed class CleansingReport(IReadOnlyList<CleansingRule> rules)
{
    public IReadOnlyList<CleansingRule> Rules { get; } = rules;

    /// <summary>The rule of an id, such as <c>CR5</c>.</summary>
    public CleansingRule this[string id] => Rules.Single(rule => rule.Id == id);
}

/// <summary>What one cleansing rule did.</summary>
/// <param name="Id"><c>CR</c> and its number.</param>
/// <param name="Named">The records that it held for, in the order of the report.</param>
/// <param name="Sums">For a rule that moves money, what it moved, by currency. It is empty for any other.</param>
internal sealed record CleansingRule(string Id, IReadOnlyList<NamedRecord> Named, IReadOnlyDictionary<string, decimal> Sums)
{
    /// <summary>What it moved in a currency, or nothing.</summary>
    public decimal Sum(string currency) => Sums.GetValueOrDefault(currency);
}

/// <summary>One record that a cleansing rule held for.</summary>
/// <param name="Number">Its account number or its customer number, as the legacy bank had it.</param>
/// <param name="Beside">What the rule names beside it, in the order of the line.</param>
internal sealed record NamedRecord(string Number, IReadOnlyList<string> Beside);
