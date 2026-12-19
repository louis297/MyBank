namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG1 R19: the command, with the verbs <c>start</c>, <c>stop</c>, <c>remove</c>, <c>backup &lt;folder&gt;</c> and
/// <c>restore &lt;folder&gt;</c>. It exits with 0 when the verb was carried out, 1 when it failed or was refused,
/// and 2 when the arguments are wrong.
/// </summary>
public static class Command
{
    public const int Done = 0;
    public const int Failed = 1;
    public const int Wrong = 2;

    public static Task<int> Run(IReadOnlyList<string> arguments, ToolingContext context) => Task.FromResult(-1);
}
