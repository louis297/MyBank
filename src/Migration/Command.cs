namespace MyBank.Migration;

/// <summary>
/// MG4 R1 and R5: the command of the migration tool. It reads the verb, and hands the rest of the arguments, the reader of
/// the environment, the two outputs and the clock to the part that offers the verb. It holds nothing of an extract.
/// </summary>
internal static class Command
{
    /// <summary>The exit code for arguments that are wrong.</summary>
    public const int Wrong = 2;

    public static async Task<int> Run(
        IReadOnlyList<string> arguments, Func<string, string?> environment, TextWriter output, TextWriter error, TimeProvider time)
    {
        await error.WriteLineAsync(arguments.Count == 0 ? "Give a verb." : $"There is no verb {arguments[0]}.");
        return Wrong;
    }
}
