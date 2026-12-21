using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.Architecture.Tests;

/// <summary>
/// Which project owns each table (CH2 R14, ADR 0002 point 16): the owner that the first line of the script that creates
/// it names, read from the schema scripts as the script tests read them.
/// </summary>
public static partial class TableOwners
{
    /// <summary>The owner of each table, by "schema.table", from the scripts of database/schema under the root.</summary>
    public static IReadOnlyList<(string Schema, string Table, string Owner)> Read(string root)
    {
        var folder = Path.Combine(root, "database", "schema");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var owners = new List<(string, string, string)>();
        foreach (var path in Directory.GetFiles(folder, "*.sql").Order(StringComparer.Ordinal))
        {
            var text = File.ReadAllText(path);
            var owner = OwnerLine().Match(text);
            if (!owner.Success)
            {
                continue;
            }

            var tree = new TSql160Parser(initialQuotedIdentifiers: true).Parse(new StringReader(text), out _);
            var creates = new Creates();
            tree.Accept(creates);
            owners.AddRange(creates.Tables.Select(table => (table.Schema, table.Table, owner.Groups[1].Value)));
        }

        return owners;
    }

    [GeneratedRegex(@"\A\uFEFF?-- owner: (\S+)\r?$", RegexOptions.Multiline)]
    private static partial Regex OwnerLine();

    private sealed class Creates : TSqlFragmentVisitor
    {
        public List<(string Schema, string Table)> Tables { get; } = [];

        public override void Visit(CreateTableStatement node)
        {
            if (node.SchemaObjectName.SchemaIdentifier is { } schema)
            {
                Tables.Add((schema.Value, node.SchemaObjectName.BaseIdentifier.Value));
            }
        }
    }
}
