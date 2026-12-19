namespace MyBank.Legacy.Tooling;

/// <summary>LG1 R29, R30: <c>backup &lt;folder&gt;</c>.</summary>
public static class Backup
{
    public static Task Run(ToolingContext context, string folder) => Task.CompletedTask;
}
