using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG1 R19: the command, with the verbs <c>start</c>, <c>stop</c>, <c>remove</c>, <c>load</c> (LG2 R11),
/// <c>plan &lt;business date&gt;</c> (LG3 R20), <c>book</c> (LG3 R21), <c>backup &lt;folder&gt;</c> and <c>restore &lt;folder&gt;</c>. It exits with 0 when the verb was carried out, 1 when it failed or was refused,
/// and 2 when the arguments are wrong. It writes a line to standard output for each thing it did, and to standard
/// error why it stopped.
/// </summary>
public static class Command
{
    public const int Done = 0;
    public const int Failed = 1;
    public const int Wrong = 2;

    private static readonly string[] VerbsWithFolder = ["backup", "restore"];
    private static readonly string[] VerbsAlone = ["stop", "remove", "load", "book"];
    private const string PlanVerb = "plan";
    private const string DateFormat = "yyyy-MM-dd";

    public static async Task<int> Run(IReadOnlyList<string> arguments, ToolingContext context)
    {
        if (Check(arguments) is { } wrong)
        {
            await context.Error.WriteLineAsync(wrong);
            await context.Error.WriteLineAsync("Usage: start | stop | remove | load | plan <business date> | book | backup <folder> | restore <folder>");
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
                case "load":
                    await Load(context);
                    break;
                case "book":
                    await Book(context);
                    break;
                case PlanVerb:
                    await context.Output.WriteAsync(Generator.PlanOf(BankInput.Default, ReadDate(arguments[1])!.Value).Text);
                    break;
                case "backup":
                    await Backup.Run(context, arguments[1]);
                    break;
                case "restore":
                    await Restore.Run(context, arguments[1]);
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
        if (verb == PlanVerb)
        {
            return CheckPlan(arguments);
        }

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

    /// <summary>
    /// LG3 R20: <c>plan</c> takes one business date, written <c>yyyy-MM-dd</c>, not before the default bank's first.
    /// </summary>
    private static string? CheckPlan(IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2)
        {
            return $"The verb plan needs a business date, written {DateFormat}.";
        }

        if (arguments.Count > 2)
        {
            return $"One argument too many: {arguments[2]}.";
        }

        if (ReadDate(arguments[1]) is not { } date)
        {
            return $"{arguments[1]} is not a business date written {DateFormat}.";
        }

        var first = BankInput.Default.FirstBusinessDate;
        return date < first
            ? $"{arguments[1]} is before the first business date of the bank, {first.ToString(DateFormat, CultureInfo.InvariantCulture)}."
            : null;
    }

    private static DateOnly? ReadDate(string text) =>
        DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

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

    /// <summary>
    /// LG2 R11: loads the reference data into the Fineract that <c>start</c> brought up. It starts nothing and makes
    /// no password.
    /// </summary>
    private static async Task Load(ToolingContext context)
    {
        var bank = new LegacyBank(context);
        var api = bank.Store.Find(PasswordName.Api)
            ?? throw new ToolingException($"The password store {bank.Store.Path} has no api password. start comes first: it makes the password and brings Fineract up.");
        int changes;
        try
        {
            changes = await ReferenceLoad.Run(bank.Client(api), context.Output);
        }
        catch (FineractFailure failure) when (failure.Kind == FailureKind.Unreachable)
        {
            throw new ToolingException($"{failure.Message} start comes first: it brings Fineract up.", failure);
        }

        if (changes == 0)
        {
            await context.Output.WriteLineAsync("Nothing was changed.");
        }
    }

    /// <summary>
    /// LG3 R21: carries out the plan of Fineract's business date. It starts nothing, makes no password, loads no
    /// reference data and moves no business date.
    /// </summary>
    private static async Task Book(ToolingContext context)
    {
        var bank = new LegacyBank(context);
        var api = bank.Store.Find(PasswordName.Api)
            ?? throw new ToolingException($"The password store {bank.Store.Path} has no api password. start comes first: it makes the password and brings Fineract up.");
        int changes;
        try
        {
            changes = await Booking.Run(bank.Client(api), BankInput.Default, context.Output);
        }
        catch (FineractFailure failure) when (failure.Kind == FailureKind.Unreachable)
        {
            throw new ToolingException($"{failure.Message} start comes first: it brings Fineract up.", failure);
        }

        if (changes == 0)
        {
            await context.Output.WriteLineAsync("Nothing was changed.");
        }
    }

    private static async Task Stop(ToolingContext context)
    {
        await new LegacyBank(context).Compose.Require("Stopping the containers", "stop");
        await context.Output.WriteLineAsync("Stopped the containers of Fineract and its database. The volume and the password store stay.");
    }

    private static async Task Remove(ToolingContext context)
    {
        await new LegacyBank(context).Compose.Require("Removing the legacy bank", "down", "--volumes");
        await context.Output.WriteLineAsync("Removed the containers, the network and the volume mybank-fineract-db-data. The password store stays.");
    }
}
