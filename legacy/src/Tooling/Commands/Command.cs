namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG1 R19: the command, with the verbs <c>start</c>, <c>stop</c>, <c>remove</c>, <c>backup &lt;folder&gt;</c> and
/// <c>restore &lt;folder&gt;</c>. It exits with 0 when the verb was carried out, 1 when it failed or was refused,
/// and 2 when the arguments are wrong. It writes a line to standard output for each thing it did, and to standard
/// error why it stopped.
/// </summary>
public static class Command
{
    public const int Done = 0;
    public const int Failed = 1;
    public const int Wrong = 2;

    /// <summary>
    /// What <c>stop</c> and <c>remove</c> hand Compose for the database password when the store has none (R20). The
    /// compose file refuses an empty value, and neither verb starts a container, so the value is never used.
    /// </summary>
    private const string NoPassword = "not-used-to-stop-or-remove";

    private static readonly string[] VerbsWithFolder = ["backup", "restore"];
    private static readonly string[] VerbsAlone = ["stop", "remove"];

    public static async Task<int> Run(IReadOnlyList<string> arguments, ToolingContext context)
    {
        if (Check(arguments) is { } wrong)
        {
            await context.Error.WriteLineAsync(wrong);
            await context.Error.WriteLineAsync("Usage: start | stop | remove | backup <folder> | restore <folder>");
            return Wrong;
        }

        try
        {
            switch (arguments[0])
            {
                case "start":
                    await Start(context);
                    break;
                case "stop":
                    await Stop(context);
                    break;
                case "remove":
                    await Remove(context);
                    break;
                case "backup":
                    await Backup.Run(context, arguments[1]);
                    break;
                default:
                    throw new ToolingException($"The verb {arguments[0]} is not built yet.");
            }

            return Done;
        }
        catch (ToolingException exception)
        {
            await context.Error.WriteLineAsync(exception.Message);
            return Failed;
        }
    }

    private static string? Check(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return "Give a verb.";
        }

        var verb = arguments[0];
        if (verb != "start" && !VerbsAlone.Contains(verb) && !VerbsWithFolder.Contains(verb))
        {
            return $"There is no verb {verb}.";
        }

        var expected = VerbsWithFolder.Contains(verb) ? 2 : 1;
        if (arguments.Count < expected)
        {
            return $"The verb {verb} needs a folder.";
        }

        return arguments.Count > expected ? $"One argument too many: {arguments[expected]}." : null;
    }

    private static Compose ComposeWithoutMakingPasswords(ToolingContext context)
    {
        var store = new PasswordStore(context.StorePath, context.Random);
        return new Compose(context.Docker, context.LegacyFolder, store.Find(PasswordName.Database) ?? NoPassword);
    }

    /// <summary>R22: the database server, Fineract, the credential, in this order.</summary>
    private static async Task Start(ToolingContext context)
    {
        var bank = new LegacyBank(context);
        bank.MakePasswords();
        await bank.StartDatabaseServer(createDatabases: true);
        await bank.StartFineract();
        await bank.EnsureCredential();
        await Finish(context, bank);
    }

    /// <summary>Writes what was changed, or that nothing was, and then the base address of the API (R22, R26).</summary>
    private static async Task Finish(ToolingContext context, LegacyBank bank)
    {
        if (bank.Changes == 0)
        {
            await context.Output.WriteLineAsync("Nothing was changed.");
        }

        await context.Output.WriteLineAsync(FineractAddress.Api.AbsoluteUri);
    }

    private static async Task Stop(ToolingContext context)
    {
        await ComposeWithoutMakingPasswords(context).Require("Stopping the containers", "stop");
        await context.Output.WriteLineAsync("Stopped the containers of Fineract and its database. The volume and the password store stay.");
    }

    private static async Task Remove(ToolingContext context)
    {
        await ComposeWithoutMakingPasswords(context).Require("Removing the legacy bank", "down", "--volumes");
        await context.Output.WriteLineAsync("Removed the containers, the network and the volume mybank-fineract-db-data. The password store stays.");
    }
}
