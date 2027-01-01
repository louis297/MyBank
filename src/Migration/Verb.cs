using MyBank.Migration.Extract;
using MyBank.Migration.Forwarding;
using MyBank.Migration.Loading;

namespace MyBank.Migration;

/// <summary>What a verb is given (MG4 R5, MG5 R2).</summary>
/// <param name="Arguments">The arguments after the verb. Nothing is wrong with them.</param>
/// <param name="Environment">The environment variables, by their names.</param>
/// <param name="Output">What the verb did.</param>
/// <param name="Error">Why it did not.</param>
/// <param name="Time">The clock.</param>
/// <param name="Load">How a load asks the core.</param>
/// <param name="Forward">How a parallel run asks the core, and how it waits.</param>
internal sealed record VerbRun(
    IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string?> Environment,
    TextWriter Output,
    TextWriter Error,
    TimeProvider Time,
    LoadSetup Load,
    ForwardSetup Forward);

/// <summary>A verb of the command: of the legacy side, or of the bank's.</summary>
/// <param name="Name">Its name, as it is written after the command.</param>
/// <param name="Usage">The verb with its arguments, for a person.</param>
/// <param name="WhatIsWrong">What is wrong with the arguments after the verb, or null when nothing is.</param>
/// <param name="Run">Carries it out, and gives the exit code.</param>
internal sealed record Verb(string Name, string Usage, Func<IReadOnlyList<string>, string?> WhatIsWrong, Func<VerbRun, Task<int>> Run)
{
    /// <summary>A verb of the legacy side, which reads a variable by its name and is not told which there are.</summary>
    public static Verb Of(LegacySideVerb verb) => new(
        verb.Name, verb.Usage, verb.WhatIsWrong, run => verb.Run(run.Arguments, run.Environment.GetValueOrDefault, run.Output, run.Error, run.Time));
}

/// <summary>The exit codes of the command (MG4 R5, MG5 R2).</summary>
internal static class ExitCode
{
    /// <summary>The verb was carried out, and found nothing wrong.</summary>
    public const int Done = 0;

    /// <summary>It was refused, it stopped or it failed.</summary>
    public const int Failed = 1;

    /// <summary>The arguments or the settings are wrong. It read no file and connected to nothing.</summary>
    public const int Wrong = 2;

    /// <summary>It was carried out, and what it found does not agree: a migration transit account that is not at zero, or a reconciliation that fails.</summary>
    public const int DoesNotAgree = 3;
}
