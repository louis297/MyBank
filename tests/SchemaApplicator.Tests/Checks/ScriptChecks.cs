namespace MyBank.SchemaApplicator.Tests.Checks;

/// <summary>
/// The script tests that need no database (SK2 R31 to R38): they read the files of a folder of scripts with
/// Microsoft's parser for Transact-SQL and report every broken rule.
/// </summary>
public static class ScriptChecks
{
    public static IReadOnlyList<ScriptFailure> Run(string folder)
    {
        var failures = new List<ScriptFailure>();
        failures.AddRange(FolderCheck.Run(folder));
        var ownership = new Ownership();

        foreach (var path in Directory.GetFiles(folder, "*.sql").Order(StringComparer.Ordinal))
        {
            var script = ParsedScript.Read(path);
            failures.AddRange(script.Failures);
            if (script.Tree is null)
            {
                continue;
            }

            var model = ScriptModel.Of(script.Tree);
            failures.AddRange(StatementCheck.Run(script)
                .Concat(NameCheck.Run(script, model))
                .Concat(ownership.Run(script, model))
                .Concat(TypeAndClockCheck.Run(script))
                .Concat(TextColumnCheck.Run(script))
                .OrderBy(failure => failure.Line));
        }

        return failures;
    }
}
