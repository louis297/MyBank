namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// The script tests that need no database (SK2 R31 to R38): they read the files of a folder of scripts with
/// Microsoft's parser for Transact-SQL and report every broken rule.
/// </summary>
public static class ScriptChecks
{
    public static IReadOnlyList<ScriptFailure> Run(string folder) => throw new NotImplementedException();
}
