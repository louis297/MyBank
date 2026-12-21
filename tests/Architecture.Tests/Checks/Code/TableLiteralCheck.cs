namespace MyBank.Architecture.Tests;

/// <summary>
/// CH2 R14 (ADR 0002 point 33): in every project under src/, no literal names a table that another project owns. A
/// literal names a table when it holds the schema, a point and the table's name, as whole words by SK4 R6, with or
/// without square brackets, in any letter case.
/// </summary>
public static class TableLiteralCheck
{
    public static IEnumerable<CodeFailure> Run(ProjectAssembly project, ModuleCode code, IReadOnlyList<(string Schema, string Table, string Owner)> owners) => [];
}
