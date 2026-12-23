namespace MyBank.Contract.Tests;

/// <summary>The table of versions of docs/contracts/README.md (CH1 R2), as the contract tests read it.</summary>
public static class VersionTable
{
    private static readonly string[] Header = ["Major version", "Folder", "Described", "Landed"];

    /// <summary>"Landed" of a major version as it is written, without backticks: a version, or none. Null when there is no row.</summary>
    public static string? Landed(string root, int major) => Landed(MarkdownFile.Read(root, ContractPaths.Readme), major);

    /// <summary>The same, of a table that was read already.</summary>
    public static string? Landed(MarkdownFile readme, int major) => Cell(readme, major, 3);

    /// <summary>"Described" of a major version, without backticks.</summary>
    public static string? Described(string root, int major) => Cell(MarkdownFile.Read(root, ContractPaths.Readme), major, 2);

    /// <summary>The cell, when there is one table and one row for the major version in it. Otherwise null.</summary>
    private static string? Cell(MarkdownFile readme, int major, int column)
    {
        var rows = readme.Tables()
            .Where(table => table.Header.SequenceEqual(Header))
            .SelectMany(table => table.Rows)
            .Where(row => row.Cells.Count == Header.Length && row.Cells[0] == major.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .ToList();
        return rows.Count == 1 ? rows[0].Cells[column].Trim().Trim('`') : null;
    }
}
