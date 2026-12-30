namespace MyBank.Migration.Extract;

/// <summary>MG4 R5: the verb <c>extract &lt;folder&gt;</c>, which reads the legacy bank and writes an extract of it.</summary>
internal static class ExtractVerb
{
    public const string Name = "extract";

    public const string Usage = "extract <folder>";

    private const int Failed = 1;
    private const int Wrong = 2;

    /// <summary>R5: the verb takes one folder.</summary>
    public static string? WhatIsWrong(IReadOnlyList<string> arguments) => arguments switch
    {
        [] => $"The verb {Name} needs a folder.",
        [_] => null,
        [_, var second, ..] => $"One argument too many: {second}.",
    };

    public static async Task<int> Run(
        IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time)
    {
        var (settings, problems) = ExtractSettings.Read(environment);
        if (settings is null)
        {
            foreach (var problem in problems)
            {
                await error.WriteLineAsync(problem);
            }

            return Wrong;
        }

        await error.WriteLineAsync($"The verb {Name} is not built yet.");
        return Failed;
    }
}
