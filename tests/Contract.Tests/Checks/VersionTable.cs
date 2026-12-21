namespace MyBank.Contract.Tests;

/// <summary>The table of versions of docs/contracts/README.md (CH1 R2), as the contract tests read it.</summary>
public static class VersionTable
{
    /// <summary>"Landed" of a major version as it is written, without backticks: a version, or none. Null when there is no row.</summary>
    public static string? Landed(string root, int major)
    {
        var readme = MarkdownFile.Read(root, ContractPaths.Readme);
        var table = readme.Tables().Single(table => table.Header.SequenceEqual(["Major version", "Folder", "Described", "Landed"]));
        return table.Rows
            .Where(row => row.Cells.Count == 4 && row.Cells[0] == major.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Select(row => row.Cells[3].Trim().Trim('`'))
            .SingleOrDefault();
    }

    /// <summary>"Described" of a major version, without backticks.</summary>
    public static string? Described(string root, int major)
    {
        var readme = MarkdownFile.Read(root, ContractPaths.Readme);
        var table = readme.Tables().Single(table => table.Header.SequenceEqual(["Major version", "Folder", "Described", "Landed"]));
        return table.Rows
            .Where(row => row.Cells.Count == 4 && row.Cells[0] == major.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Select(row => row.Cells[2].Trim().Trim('`'))
            .SingleOrDefault();
    }
}
