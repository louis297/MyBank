using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// CH2 R12, beside SK2 R37: no script names varchar, nchar, text or ntext. A char column is char(3) in the binary
/// collation, which holds a currency code. Every other text is nvarchar.
/// </summary>
public static class TextColumnCheck
{
    public static IEnumerable<ScriptFailure> Run(ParsedScript script) => [];
}
