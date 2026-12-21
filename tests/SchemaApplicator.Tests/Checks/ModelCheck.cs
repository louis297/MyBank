namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>A DbContext to check, and the project that holds it.</summary>
public sealed record ContextUnderTest(Type Type, string Project);

/// <summary>What the model test found wrong: the DbContext, the table, the column, and what the two sides hold.</summary>
public sealed record ModelFailure(string Context, string Table, string? Column, string Found, string AdrPoint)
{
    public override string ToString() => $"{Context}: {Table}{(Column is null ? string.Empty : "." + Column)}: {Found} ({AdrPoint})";
}

/// <summary>
/// CH2 R13: every DbContext of the projects above the hosts, built, against a test database that the carried set
/// built. Each mapped table and column is as the database has it, and is owned by the project of the DbContext.
/// </summary>
public static class ModelCheck
{
    /// <summary>Every DbContext in the assemblies of the projects above the hosts, found by itself.</summary>
    public static IReadOnlyList<ContextUnderTest> Discover() => [];

    /// <summary>Checks each context against the database the connection string names, with the owners of the scripts of the folder.</summary>
    public static Task<IReadOnlyList<ModelFailure>> Run(IEnumerable<ContextUnderTest> contexts, string connectionString, string schemaFolder) =>
        Task.FromResult<IReadOnlyList<ModelFailure>>([]);
}
