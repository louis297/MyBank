namespace MyBank.Migration;

/// <summary>The migration tool, run as <c>dotnet run --project src/Migration -- &lt;verb&gt;</c> (MG4 R5).</summary>
public static class Program
{
    public static Task<int> Main(string[] args) =>
        Command.Run(args, Environment.GetEnvironmentVariable, Console.Out, Console.Error, TimeProvider.System);
}
