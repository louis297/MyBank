using System.Collections;

namespace MyBank.Migration;

/// <summary>The migration tool, run as <c>dotnet run --project src/Migration -- &lt;verb&gt;</c> (MG4 R5).</summary>
public static class Program
{
    public static Task<int> Main(string[] args) => Command.Run(args, Variables(), Console.Out, Console.Error, TimeProvider.System);

    /// <summary>Every environment variable. A verb of the bank's side also says which of them is no setting of its own (MG5 R3).</summary>
    private static Dictionary<string, string?> Variables() =>
        Environment.GetEnvironmentVariables().Cast<DictionaryEntry>().ToDictionary(variable => (string)variable.Key, variable => (string?)variable.Value, StringComparer.Ordinal);
}
