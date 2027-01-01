using System.Globalization;

namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG1 R19: the command, with the verbs <c>start</c>, <c>stop</c>, <c>remove</c>, <c>load</c> (LG2 R11),
/// <c>plan &lt;business date&gt;</c> (LG3 R20), <c>dirt &lt;business date&gt;</c> (MG6 R31), <c>book</c> (LG3 R21), <c>open</c> (LG4 R3), <c>advance &lt;business date&gt;</c> (LG4 R16), <c>rebuild</c> (LG4 R18), <c>extend</c> (MG8 R10), <c>corrupt</c> (MG6 R27), <c>report</c> (LG5 R20), <c>backup &lt;folder&gt;</c> and
/// <c>restore &lt;folder&gt;</c>. <c>plan</c>, <c>dirt</c>, <c>book</c>, <c>open</c>, <c>rebuild</c>, <c>extend</c> and <c>corrupt</c> are told their bank by input
/// words (MG6 R3). It exits with 0 when the verb was carried out, 1 when it failed or was refused, 2 when the
/// arguments are wrong, and 3 when a control report was made and one of its checks differs (MG6 R36). It writes a line to standard output for each thing it did, and to standard
/// error why it stopped.
/// </summary>
public static class Command
{
    public const int Done = 0;
    public const int Failed = 1;
    public const int Wrong = 2;
    public const int Differs = 3;

    private static readonly string[] VerbsWithFolder = ["backup", "restore"];
    private static readonly string[] VerbsAlone = ["start", "stop", "remove", "load", "report"];
    private static readonly string[] VerbsWithDate = ["plan", "dirt", "advance"];
    private static readonly string[] VerbsWithWords = ["plan", "dirt", "book", "open", "rebuild", "extend", "corrupt"];
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>MG4 R12: the one word that <c>advance</c> takes after its date. It names no bank, and is no input word.</summary>
    private const string CalculateInterest = "calculate-interest";

    private const string NothingChanged = "Nothing was changed.";

    public static async Task<int> Run(IReadOnlyList<string> arguments, ToolingContext context)
    {
        var (words, wrong) = Check(arguments);
        if (wrong is not null)
        {
            await context.Error.WriteLineAsync(wrong);
            await context.Error.WriteLineAsync("Usage: start | stop | remove | load | plan <business date> [words] | dirt <business date> [words] | book [words] | open [words] | advance <business date> [calculate-interest] | rebuild [words] | extend last=<business date> [words] | corrupt [words] | report | backup <folder> | restore <folder>");
            await context.Error.WriteLineAsync(InputWords.Usage);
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
                    await Book(context, words.Input);
                    break;
                case "open":
                    await Open(context, words.Input);
                    break;
                case "rebuild":
                    await Rebuild(context, words);
                    break;
                case "extend":
                    await Extend(context, words);
                    break;
                case "corrupt":
                    await WriteImpossibleStates(context, words.Input);
                    break;
                case "report":
                    return await Report(context);
                case "plan":
                    await context.Output.WriteAsync(Generator.PlanOf(words.Input, ReadDate(arguments[1])!.Value).Text);
                    break;
                case "dirt":
                    await context.Output.WriteAsync(DirtyDataList.Of(words.Input, ReadDate(arguments[1])!.Value).Text);
                    break;
                case "advance":
                    await AdvanceDate(context, ReadDate(arguments[1])!.Value, arguments.Skip(2).Contains(CalculateInterest));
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
        catch (Exception exception)
        {
            // LG1 R19: whatever stops a verb, it exits with 1 and says why in one line; no stack trace.
            var why = exception.Message.ReplaceLineEndings(" ");
            await context.Error.WriteLineAsync($"{arguments[0]} failed: {exception.GetType().Name}: {why}");
            return Failed;
        }
    }

    /// <summary>
    /// Checks the arguments, and gives back the bank they name, or what is wrong with them. A verb that takes no input
    /// word names the default bank and does not look at it.
    /// </summary>
    private static (InputWords Words, string? Wrong) Check(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0)
        {
            return (InputWords.None, "Give a verb.");
        }

        var verb = arguments[0];
        var withDate = VerbsWithDate.Contains(verb);
        var withFolder = VerbsWithFolder.Contains(verb);
        var withWords = VerbsWithWords.Contains(verb);
        if (!withDate && !withFolder && !withWords && !VerbsAlone.Contains(verb))
        {
            return (InputWords.None, $"There is no verb {verb}.");
        }

        var needed = withDate || withFolder ? 2 : 1;
        if (arguments.Count < needed)
        {
            return (InputWords.None, withDate ? $"The verb {verb} needs a business date, written {DateFormat}." : $"The verb {verb} needs a folder.");
        }

        var before = verb == "advance" && arguments.Count > needed && arguments[needed] == CalculateInterest ? needed + 1 : needed;
        if (!withWords && arguments.Count > before)
        {
            return (InputWords.None, $"One argument too many: {arguments[before]}.");
        }

        var (words, wrong) = withWords ? InputWords.Read(verb, arguments.Skip(before), takesLast: verb is "rebuild" or "extend") : (InputWords.None, null);
        if (verb == "extend" && wrong is null && !arguments.Any(argument => argument.StartsWith("last=", StringComparison.Ordinal)))
        {
            wrong = $"The verb {verb} needs its last business date, written last={DateFormat}.";
        }

        return (words, wrong ?? (withDate ? CheckDate(verb, arguments[1], words.Input) : null));
    }

    /// <summary>
    /// LG3 R20, LG4 R16: a business date written <c>yyyy-MM-dd</c>. For <c>plan</c> and <c>dirt</c> it is not before the first of the
    /// bank it is told. <c>advance</c> knows no plan and no bank: the earliest it takes is 2009-01-01 (MG6 R4).
    /// </summary>
    private static string? CheckDate(string verb, string text, BankInput input)
    {
        if (ReadDate(text) is not { } date)
        {
            return $"{text} is not a business date written {DateFormat}.";
        }

        if (verb == "advance")
        {
            return date < BankInput.EarliestFirstBusinessDate
                ? $"{text} is before {BusinessDates.Text(BankInput.EarliestFirstBusinessDate)}, the earliest business date of any bank."
                : null;
        }

        return date < input.FirstBusinessDate
            ? $"{text} is before the first business date of the bank, {BusinessDates.Text(input.FirstBusinessDate)}."
            : null;
    }

    /// <summary>A date written <c>yyyy-MM-dd</c>, or null for a text in any other form.</summary>
    internal static DateOnly? ReadDate(string text) =>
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
            await context.Output.WriteLineAsync(NothingChanged);
        }

        await context.Output.WriteLineAsync(FineractAddress.Api.AbsoluteUri);
    }

    /// <summary>
    /// LG2 R11: loads the reference data into the Fineract that <c>start</c> brought up. It starts nothing and makes
    /// no password.
    /// </summary>
    private static Task Load(ToolingContext context) =>
        WithFineract(context, client => ReferenceLoad.Run(client, context.Output));

    /// <summary>
    /// LG3 R21: carries out the plan of Fineract's business date, of the bank it is told. It starts nothing, makes no
    /// password, loads no reference data and moves no business date.
    /// </summary>
    private static Task Book(ToolingContext context, BankInput input) =>
        WithFineract(context, client => Booking.Run(client, input, context.Output));

    /// <summary>
    /// LG4 R3: switches Fineract's jobs off and sets the first business date of the bank it is told. It starts nothing,
    /// makes no password and loads no reference data.
    /// </summary>
    private static Task Open(ToolingContext context, BankInput input) =>
        WithFineract(context, client => Opening.Run(client, input, context.Output));

    /// <summary>
    /// LG4 R16: ends the business date given, which must be the one Fineract has. It starts nothing and books nothing.
    /// When it is asked for the interest of every account and the date was advanced already, it says that this run worked
    /// none out (MG4 R12): a figure as at the close of a date is had while the date is open, and not afterwards.
    /// </summary>
    private static Task AdvanceDate(ToolingContext context, DateOnly date, bool calculateInterest) =>
        WithFineract(
            context,
            client => Advance.Run(client, context.Time, date, calculateInterest, context.Output),
            calculateInterest
                ? $"Nothing was changed. {BusinessDates.Text(date)} was advanced already, and the interest of its accounts was not worked out by this run."
                : NothingChanged);

    /// <summary>
    /// MG6 R27: writes the impossible states of the bank it is told into Fineract's database. It starts nothing and books
    /// nothing.
    /// </summary>
    private static Task WriteImpossibleStates(ToolingContext context, BankInput input) =>
        WithFineract(context, client => Corrupt.Run(client, new LegacyBank(context).Compose, input, context.Output));

    /// <summary>
    /// LG4 R18, R19, MG6 R32: builds the baseline of the bank it is told from nothing. It removes the bank that is there
    /// without asking, starts Fineract, loads the reference data and opens it, and then books and advances each business
    /// date of the stretch in order. The advance of the last one has Fineract work out the interest of every active account,
    /// so that every figure of the baseline is as at one date (MG4 R13). For a bank with dirty data it writes the impossible
    /// states last of all, because an advance would put them right (MG6 R29), and names what it made of each kind. The
    /// first operation that fails or is refused stops it: what it built stays, and is not the baseline.
    /// </summary>
    private static async Task Rebuild(ToolingContext context, InputWords words)
    {
        var (input, stretch) = (words.Input, words.Stretch);
        await Operation("remove", null, () => Remove(context));
        await Operation("start", null, () => Start(context));
        await Operation("the load", null, () => Load(context));
        await Operation("open", null, () => Open(context, input));
        foreach (var date in stretch.Dates)
        {
            await Operation("book", date, () => Book(context, input));
            await Operation("advance", date, () => AdvanceDate(context, date, calculateInterest: date == stretch.Last));
        }

        if (input.DirtyData)
        {
            await Operation("corrupt", null, () => WriteImpossibleStates(context, input));
        }

        var held = string.Empty;
        await Operation("reading the business date", null, async () => held = await BusinessDateHeld(context));
        await context.Output.WriteLineAsync(
            $"Rebuilt the baseline of {input.Words}: the business dates from {BusinessDates.Text(stretch.First)} to {BusinessDates.Text(stretch.Last)} " +
            $"are closed, and Fineract's business date is {held}.");
        if (input.DirtyData)
        {
            var records = DirtyDataList.Of(input, stretch.Last).Records.CountBy(record => record.Kind).ToDictionary();
            foreach (var kind in Enum.GetValues<DirtyKind>())
            {
                await context.Output.WriteLineAsync($"{DirtyRecord.Word(kind)} {records.GetValueOrDefault(kind).ToString(CultureInfo.InvariantCulture)}");
            }
        }

        static Task Operation(string operation, DateOnly? date, Func<Task> run) =>
            Command.Operation("rebuild", operation, date, run, "What it built stays, and is not the baseline. The way on is rebuild again, which starts from nothing.");
    }

    /// <summary>Fineract's business date for a line of output, or that it has none.</summary>
    private static async Task<string> BusinessDateHeld(ToolingContext context) =>
        await WithClient(context, BusinessDates.Read) is { } held ? BusinessDates.Text(held) : "none";

    /// <summary>
    /// MG8 R10 to R12: carries the bank that Fineract holds on, from its business date to the last one that the words name. It is <c>rebuild</c> without its beginning:
    /// it books and advances each date in order, and the advance of the last one asks for the interest of every active account, so that an extract can be made as at
    /// it. A bank with dirty data has its impossible states put right first, when there is a date to book. What stops it leaves what was booked and advanced, and
    /// the same command goes on from there.
    /// </summary>
    private static async Task Extend(ToolingContext context, InputWords words)
    {
        var (input, last) = (words.Input, words.Stretch.Last);
        var first = await WithClient(context, BusinessDates.Read)
            ?? throw new ToolingException("Fineract has no business date, so there is no bank to carry on. rebuild builds one. Nothing was written.");
        if (first > last.AddDays(1))
        {
            throw new ToolingException($"Fineract's business date is {BusinessDates.Text(first)}, and it has closed more than {BusinessDates.Text(last)}, the last date to close. Nothing was written.");
        }

        if (first > last)
        {
            await context.Output.WriteLineAsync($"{NothingChanged} {BusinessDates.Text(last)} is closed, and Fineract's business date is {BusinessDates.Text(first)}.");
            return;
        }

        if (input.DirtyData)
        {
            await OperationOfExtend("putting the impossible states right", null, () => WithClient(context, async client =>
            {
                await PuttingRight.Run(client, input, first.AddDays(-1), context.Output);
                return 0;
            }));
        }

        for (var date = first; date <= last; date = date.AddDays(1))
        {
            var day = date;
            await OperationOfExtend("book", day, () => Book(context, input));
            await OperationOfExtend("advance", day, () => AdvanceDate(context, day, calculateInterest: day == last));
        }

        await context.Output.WriteLineAsync(
            $"Carried on the bank {input.Words}: the business dates from {BusinessDates.Text(first)} to {BusinessDates.Text(last)} are closed, and Fineract's business date is " +
            $"{await BusinessDateHeld(context)}. It is no baseline any more.");

        Task OperationOfExtend(string operation, DateOnly? date, Func<Task> run) => Operation(
            "extend", operation, date, run, "What it booked and advanced stays. The way on is the same extend again, which goes on from the business date that Fineract has.");
    }

    /// <summary>
    /// LG4 R19 and MG8 R12: one operation of a verb that calls many. A failure or a refusal names the operation and, for a business date, the date, and says what the
    /// way on is.
    /// </summary>
    private static async Task Operation(string verb, string operation, DateOnly? date, Func<Task> run, string wayOn)
    {
        try
        {
            await run();
        }
        catch (ToolingException exception)
        {
            var of = date is { } day ? $" of {BusinessDates.Text(day)}" : string.Empty;
            throw new ToolingException(
                $"{verb} stopped at {operation}{of}.{Environment.NewLine}{exception.Message}{Environment.NewLine}{wayOn}", exception);
        }
    }

    /// <summary>
    /// Runs one operation on the Fineract that <c>start</c> brought up, as mifos with the store's api password, and
    /// writes that nothing was changed when it changed nothing. Without the password, or when Fineract cannot be
    /// reached, it fails and says that <c>start</c> comes first.
    /// </summary>
    private static async Task WithFineract(ToolingContext context, Func<FineractClient, Task<int>> operation, string nothing = NothingChanged)
    {
        if (await WithClient(context, operation) == 0)
        {
            await context.Output.WriteLineAsync(nothing);
        }
    }

    /// <summary>
    /// Runs one operation on the Fineract that <c>start</c> brought up, as mifos with the store's api password.
    /// Without the password, or when Fineract cannot be reached, it fails and says that <c>start</c> comes first.
    /// </summary>
    private static async Task<T> WithClient<T>(ToolingContext context, Func<FineractClient, Task<T>> operation)
    {
        var bank = new LegacyBank(context);
        var api = bank.Store.Find(PasswordName.Api)
            ?? throw new ToolingException($"The password store {bank.Store.Path} has no api password. start comes first: it makes the password and brings Fineract up.");
        try
        {
            return await operation(bank.Client(api));
        }
        catch (FineractFailure failure) when (failure.Kind == FailureKind.Unreachable)
        {
            throw new ToolingException($"{failure.Message} start comes first: it brings Fineract up.", failure);
        }
    }

    /// <summary>
    /// LG5 R17, R20, R21: writes the control report to standard output, and nothing else. The text is written only
    /// when every read has ended. A check that differs does not stop it: the whole text is written, standard error
    /// gets one line for each check that differs, and the verb exits with 3 (MG6 R36). It starts nothing, makes no password and
    /// writes nothing to Fineract.
    /// </summary>
    private static async Task<int> Report(ToolingContext context)
    {
        var report = await WithClient(context, Reporting.Make);
        await context.Output.WriteAsync(report.Text);
        foreach (var check in report.Checks.Where(check => !check.Agrees))
        {
            await context.Error.WriteLineAsync(check.Explanation);
        }

        return report.Differs ? Differs : Done;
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
