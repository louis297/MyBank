using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MyBank.Migration.Domain;
using MyBank.Migration.Packages;
using MyBank.SchemaApplicator;

namespace MyBank.Migration;

/// <summary>What the verbs of the bank's side have in common (MG5 R2 to R4): the settings, the start-up check, the core, and how a failure is said.</summary>
internal static class BankSide
{
    /// <summary>Carries a verb out over the core that the settings name.</summary>
    /// <param name="verb">The name of the verb.</param>
    /// <param name="named">The GL accounts that its settings name.</param>
    /// <param name="run">What the verb was given.</param>
    /// <param name="carryOut">The verb, once the start-up check has passed. It gives the exit code.</param>
    public static async Task<int> Run(string verb, NamedGlAccounts named, VerbRun run, Func<IServiceProvider, MigrationSettings, Task<int>> carryOut)
    {
        if (MigrationSettings.Read(run.Environment, named, out var problems) is not { } settings)
        {
            return await Say(run.Error, problems, ExitCode.Wrong);
        }

        try
        {
            var check = await StartupCheck.RunAsCoreAsync(settings.Core, ScriptSet.Carried);
            switch (check.Result)
            {
                case StartupCheckResult.ConfigurationWrong:
                    return await Say(run.Error, [MigrationSettings.CoreProblem], ExitCode.Wrong);
                case StartupCheckResult.Refused:
                    return await Say(run.Error, [.. check.Problems.Select(problem => $"Start-up check: {problem}")], ExitCode.Failed);
            }

            await using var core = CoreComposition.Compose(settings, run.Error, run.Time);
            return await carryOut(core, settings);
        }
        catch (PackageRefused refused)
        {
            return await Say(run.Error, [$"The package is refused. {refused.Message}"], ExitCode.Failed);
        }
        catch (RunRefused refused)
        {
            return await Say(run.Error, [refused.Message], ExitCode.Failed);
        }
        catch (Exception failure)
        {
            // Only the message of a file that cannot be read or written is passed on: it holds a path. That of the database could hold a value of a row.
            var what = failure switch
            {
                IOException or UnauthorizedAccessException => $": {failure.Message.ReplaceLineEndings(" ")}",
                SqlException error => $": SQL Server error {error.Number}",
                DbUpdateException { InnerException: SqlException error } => $": SQL Server error {error.Number}",
                _ => string.Empty,
            };
            return await Say(run.Error, [$"{verb} failed: {failure.GetType().Name}{what}"], ExitCode.Failed);
        }
    }

    /// <summary>Writes lines, and gives the exit code back.</summary>
    public static async Task<int> Say(TextWriter writer, IEnumerable<string> lines, int exit)
    {
        foreach (var line in lines)
        {
            await writer.WriteLineAsync(line);
        }

        return exit;
    }
}
