using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// One script file, read: its owner line (SK2 R32) and its tree from the parser for SQL Server 2022 (R31).
/// </summary>
public sealed partial class ParsedScript
{
    public const string Database = "database";

    public static readonly IReadOnlyList<string> Owners = ["Core.Ledger", "Core.Products", "Core.Accounts", "Core.Interest", "Core.Eod", "Channels", "Payments", Database];

    private ParsedScript(string file, string? owner, TSqlScript? tree, IReadOnlyList<ScriptFailure> failures)
    {
        File = file;
        Owner = owner;
        Tree = tree;
        Failures = failures;
    }

    public string File { get; }

    /// <summary>The owner the first line names, or null when the line is missing or names no known owner.</summary>
    public string? Owner { get; }

    /// <summary>The parsed script, or null when the parser could not read it.</summary>
    public TSqlScript? Tree { get; }

    /// <summary>What reading the script found wrong: its owner line, and any syntax error.</summary>
    public IReadOnlyList<ScriptFailure> Failures { get; }

    public static ParsedScript Read(string path)
    {
        var file = Path.GetFileName(path);
        var text = Applying.TextOf(new Script(file, System.IO.File.ReadAllBytes(path)));
        var failures = new List<ScriptFailure>();

        string? owner = null;
        var firstLine = text.Split('\n')[0].TrimEnd('\r');
        var match = OwnerLine().Match(firstLine);
        if (!match.Success)
        {
            failures.Add(new ScriptFailure(file, 1, "no owner line: the first line is not '-- owner: <owner>'", Points.Adr0002(16)));
        }
        else if (!Owners.Contains(match.Groups[1].Value, StringComparer.Ordinal))
        {
            failures.Add(new ScriptFailure(
                file, 1, $"the owner {match.Groups[1].Value}, which is not Core.Ledger, Core.Products, Core.Accounts, Core.Interest, Core.Eod, Channels, Payments or database", Points.Adr0002(16)));
        }
        else
        {
            owner = match.Groups[1].Value;
        }

        var parser = new TSql160Parser(initialQuotedIdentifiers: true);
        var tree = (TSqlScript)parser.Parse(new StringReader(text), out var errors);
        foreach (var error in errors)
        {
            failures.Add(new ScriptFailure(file, error.Line, $"a syntax error: {error.Message}", Points.Adr0002(31)));
        }

        return new ParsedScript(file, owner, errors.Count == 0 ? tree : null, failures);
    }

    [GeneratedRegex("^-- owner: (\\S+)$", RegexOptions.CultureInvariant)]
    private static partial Regex OwnerLine();
}
