namespace MyBank.Legacy.Tooling;

/// <summary>
/// The command of the legacy tooling (LG1 R19), run as <c>dotnet run --project legacy/src/Tooling -- &lt;verb&gt;</c>.
/// It hands the command the real Docker, network and time, and the password store's own path (R12, R21).
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        string legacyFolder;
        try
        {
            legacyFolder = FindLegacyFolder(AppContext.BaseDirectory);
        }
        catch (ToolingException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message);
            return Command.Failed;
        }

        using var network = new SocketsHttpHandler();
        var context = new ToolingContext(
            new DockerProcess(),
            network,
            TimeProvider.System,
            CryptographicRandom.Instance,
            legacyFolder,
            PasswordStore.DefaultPath(),
            Console.Out,
            Console.Error);
        return await Command.Run(args, context);
    }

    /// <summary>LG1 R20: the folder that holds <c>MyBank.Legacy.slnx</c>, walking up from <paramref name="start"/>.</summary>
    internal static string FindLegacyFolder(string start)
    {
        for (var folder = new DirectoryInfo(start); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "MyBank.Legacy.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new ToolingException($"No folder above {start} holds MyBank.Legacy.slnx, so the folder legacy/ cannot be found.");
    }
}
