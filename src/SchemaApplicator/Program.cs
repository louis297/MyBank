namespace MyBank.SchemaApplicator;

/// <summary>
/// The command (SK2 R4 to R6): one verb, provision, apply or reset, with its configuration in five environment
/// variables.
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var environment = Environment.GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value, StringComparer.Ordinal);
        return await Run(args, environment, Console.Out, Console.Error);
    }

    /// <summary>Runs the command with the given arguments and environment, writing to the given writers.</summary>
    internal static Task<int> Run(
        IReadOnlyList<string> args,
        IReadOnlyDictionary<string, string?> environment,
        TextWriter output,
        TextWriter error) =>
        throw new NotImplementedException();
}
