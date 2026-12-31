namespace MyBank.Migration.Extract;

/// <summary>
/// MG9 R15 and R16: the cleansing report of a package, as lines: for each of the eleven rules, in their order, the number of records
/// that it held for, each of them, and for a rule that moves money the sums. It holds no name of a customer and no tax number.
/// </summary>
internal static class CleansingReport
{
    /// <summary>The number of the form: a change to a line changes it, and that of the package with it.</summary>
    private const int Form = 1;

    public static IEnumerable<string> Of(IReadOnlyList<CleansingRule> rules) =>
    [
        $"cleansing-report {ProfileText.Number(Form)}",
        .. rules.SelectMany(rule => (string[])
        [
            $"rule {rule.Id} {ProfileText.Number(rule.Named.Count)}",
            .. rule.Named.Select(named => $"named {rule.Id} {named}"),
            .. rule.Sums.Select(sum => $"sum {rule.Id} {sum.Currency} {ReadAmount.Plain(sum.Amount)}"),
        ]),
    ];
}
