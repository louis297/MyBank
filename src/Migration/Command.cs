using MyBank.Migration.Extract;
using MyBank.Migration.Loading;
using MyBank.Migration.Reconciling;

namespace MyBank.Migration;

/// <summary>
/// MG4 R1 and R5, and MG5 R2: the command of the migration tool. It reads the verb, and hands the rest of the arguments, the environment variables, the two
/// outputs and the clock to the part that offers the verb: the three of the legacy side, and the two of the bank's.
/// </summary>
internal static class Command
{
    private static readonly IReadOnlyList<Verb> Verbs = [.. LegacySideVerb.All.Select(Verb.Of), LoadVerb.Verb, ReconcileVerb.Verb];

    /// <param name="arguments">The verb and its arguments.</param>
    /// <param name="environment">The environment variables, by their names.</param>
    /// <param name="output">What the verb did.</param>
    /// <param name="error">Why it did not.</param>
    /// <param name="time">The clock.</param>
    /// <param name="load">How a load asks the core, or null for the usual way. Only a test gives another.</param>
    public static async Task<int> Run(
        IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time, LoadSetup? load = null)
    {
        var verb = arguments.Count == 0 ? null : Verbs.FirstOrDefault(offered => offered.Name == arguments[0]);
        IReadOnlyList<string> rest = [.. arguments.Skip(1)];
        var wrong = verb is not null ? verb.WhatIsWrong(rest)
            : arguments.Count == 0 ? "Give a verb."
            : $"There is no verb {arguments[0]}.";
        if (wrong is null)
        {
            return await verb!.Run(new VerbRun(rest, environment, output, error, time, load ?? LoadSetup.Usual));
        }

        await error.WriteLineAsync(wrong);
        await error.WriteLineAsync($"Usage: {string.Join(" | ", Verbs.Select(offered => offered.Usage))}");
        return ExitCode.Wrong;
    }
}
