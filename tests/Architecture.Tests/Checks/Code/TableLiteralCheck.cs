using System.Text.RegularExpressions;

namespace MyBank.Architecture.Tests;

/// <summary>
/// CH2 R14 (ADR 0002 point 33): in every project under src/, no literal names a table that another project owns. A
/// literal names a table when it holds the schema, a point and the table's name, as whole words by SK4 R6, with or
/// without square brackets, in any letter case.
/// </summary>
public static class TableLiteralCheck
{
    private const string WordCharacter = @"[\p{L}\p{Nd}_@#$]";

    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code, IReadOnlyList<(string Schema, string Table, string Owner)> owners)
    {
        var others = owners
            .Where(owner => !string.Equals(owner.Owner, project.ShortName, StringComparison.Ordinal))
            .Select(owner => (owner.Schema, owner.Table, owner.Owner, Pattern: Pattern(owner.Schema, owner.Table)))
            .ToList();

        return from use in code.Literals
               from other in others
               where other.Pattern.IsMatch(use.Text)
               select new CodeFailure(
                   project.File, TypeKinds.OwnerName(use.Owner), $"the table {other.Schema}.{other.Table}, owned by {other.Owner}",
                   Adr0002.Point(33), use.Place.Source, use.Place.Line);
    }

    private static Regex Pattern(string schema, string table) => new(
        $@"(?<!{WordCharacter})\[?{Regex.Escape(schema)}\]?\.\[?{Regex.Escape(table)}\]?(?!{WordCharacter})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
