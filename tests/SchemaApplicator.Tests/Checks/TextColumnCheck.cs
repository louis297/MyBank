using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// CH2 R12, beside SK2 R37: no script names varchar, nchar, text or ntext. A char column is char(3) in the binary
/// collation, which holds a currency code. Every other text is nvarchar.
/// </summary>
public static class TextColumnCheck
{
    /// <summary>The collation of a currency column (ADR 0004 point 12).</summary>
    public const string BinaryCollation = "Latin1_General_100_BIN2";

    private static readonly Dictionary<SqlDataTypeOption, string> ForbiddenTypes = new()
    {
        [SqlDataTypeOption.VarChar] = "varchar",
        [SqlDataTypeOption.NChar] = "nchar",
        [SqlDataTypeOption.Text] = "text",
        [SqlDataTypeOption.NText] = "ntext",
    };

    public static IEnumerable<ScriptFailure> Run(ParsedScript script)
    {
        var visitor = new Visitor(script.File);
        script.Tree!.Accept(visitor);
        return visitor.Failures;
    }

    private sealed class Visitor(string file) : TSqlFragmentVisitor
    {
        public List<ScriptFailure> Failures { get; } = [];

        public override void Visit(SqlDataTypeReference node)
        {
            if (ForbiddenTypes.TryGetValue(node.SqlDataTypeOption, out var name))
            {
                Failures.Add(new ScriptFailure(file, node.StartLine, $"the type {name}", Points.Adr0002(8)));
            }
            else if (node.SqlDataTypeOption == SqlDataTypeOption.Char && !IsThree(node))
            {
                var length = node.Parameters.Count == 1 ? node.Parameters[0].Value : string.Empty;
                Failures.Add(new ScriptFailure(file, node.StartLine, $"the type char({length}), where a char column is char(3)", Points.Adr0004(12)));
            }
        }

        public override void Visit(ColumnDefinition node)
        {
            if (node.DataType is SqlDataTypeReference { SqlDataTypeOption: SqlDataTypeOption.Char } type && IsThree(type) &&
                !string.Equals(node.Collation?.Value, BinaryCollation, StringComparison.OrdinalIgnoreCase))
            {
                Failures.Add(new ScriptFailure(file, node.StartLine, $"a char(3) column without the collation {BinaryCollation}", Points.Adr0004(12)));
            }
        }

        private static bool IsThree(SqlDataTypeReference type) =>
            type.Parameters.Count == 1 && type.Parameters[0].Value == "3";
    }
}
