namespace MyBank.Legacy.Tooling;

/// <summary>
/// Docker Compose on the compose file of <c>legacy/</c> (LG1 R11, R20). Every call is handed both values the
/// compose file takes, in the environment of the process.
/// </summary>
public sealed class Compose(IDocker docker, string legacyFolder, string databasePassword)
{
    /// <summary>The port Fineract's API is published at (LG1 R9). It is written here and nowhere else in code.</summary>
    public const int FineractPort = 14480;

    public const string DatabasePasswordVariable = "MYBANK_LEGACY_DB_PASSWORD";
    public const string PortVariable = "MYBANK_LEGACY_FINERACT_PORT";

    public string File { get; } = Path.Combine(legacyFolder, "compose.yaml");

    /// <summary>Runs <c>docker compose -f &lt;file&gt;</c> with the given arguments.</summary>
    public Task<DockerResult> Run(IReadOnlyList<string> arguments, byte[]? input = null) =>
        docker.Run(
            ["compose", "-f", File, .. arguments],
            new Dictionary<string, string>
            {
                [DatabasePasswordVariable] = databasePassword,
                [PortVariable] = FineractPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
            },
            input);

    /// <summary>Runs the arguments and fails, repeating what Compose wrote, unless they succeed.</summary>
    public async Task<DockerResult> Require(string what, params string[] arguments)
    {
        var result = await Run(arguments);
        if (!result.Succeeded)
        {
            throw new ToolingException($"{what} failed. Compose wrote: {result.Error.Trim()}");
        }

        return result;
    }
}
