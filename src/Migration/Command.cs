using MyBank.Migration.Extract;

namespace MyBank.Migration;

/// <summary>
/// MG4 R1 and R5: the command of the migration tool. It reads the verb, and hands the rest of the arguments, the
/// environment variables, the two outputs and the clock to the part that offers the verb. It holds nothing of an extract.
/// </summary>
internal static class Command
{
    /// <summary>The exit code for arguments that are wrong. A verb gives its own: 0 when it was carried out, 1 when it was refused or failed.</summary>
    public const int Wrong = 2;

    public static async Task<int> Run(
        IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time)
    {
        var verb = arguments.Count == 0 ? null : LegacySideVerb.All.FirstOrDefault(offered => offered.Name == arguments[0]);
        IReadOnlyList<string> rest = [.. arguments.Skip(1)];
        var wrong = verb is not null ? verb.WhatIsWrong(rest)
            : arguments.Count == 0 ? "Give a verb."
            : $"There is no verb {arguments[0]}.";
        if (wrong is null)
        {
            return await verb!.Run(rest, environment.GetValueOrDefault, output, error, time);
        }

        await error.WriteLineAsync(wrong);
        await error.WriteLineAsync($"Usage: {string.Join(" | ", LegacySideVerb.All.Select(offered => offered.Usage))}");
        return Wrong;
    }
}
