namespace MyBank.Legacy.Tooling;

/// <summary>
/// LG4 R7 to R14: an advance, one operation of the tooling. It ends one business date in Fineract: it reads (R8),
/// does the end-of-day work of the date, which is the interest that is due (R10), the interest of every account when it is
/// asked for (MG4 R12) and then the job <c>ACC_RBAL</c> (R11), and last moves Fineract's business date to the day after
/// (R12). It sends one request at a time, knows no plan (R9), and reads the time only to wait for the
/// job, through the <see cref="TimeProvider"/> it is handed (R22).
/// </summary>
public static class Advance
{
    /// <summary>R11: how often the job is read while it runs, and for how long at most.</summary>
    public static readonly TimeSpan JobInterval = TimeSpan.FromMilliseconds(500);

    public static readonly TimeSpan JobLimit = TimeSpan.FromSeconds(120);

    /// <summary>
    /// Advances <paramref name="date"/> and gives back how many things it changed: none when the date was advanced already.
    /// With <paramref name="calculateInterest"/> it has Fineract work out the interest of every active account first.
    /// </summary>
    public static async Task<int> Run(FineractClient client, TimeProvider time, DateOnly date, bool calculateInterest, TextWriter output)
    {
        var held = await BusinessDates.Read(client);
        var jobs = Job.List(await Requests.Get(client, "/jobs"));
        switch (Finding.Of(held, jobs, date))
        {
            case Finding.AdvancedAlready:
                return 0;
            case Finding.Refused refused:
                throw new ToolingException($"{refused.Reason} Nothing was written.");
            case Finding.ToAdvance toAdvance:
                var run = new Day(client, time, date, output);
                if (Interest.IsDue(date))
                {
                    await run.PostInterest();
                }

                if (calculateInterest)
                {
                    await run.CalculateInterest();
                }

                await run.Job(toAdvance.UsedJob);
                await run.Move();
                return run.Changes;
            default:
                throw new InvalidOperationException();
        }
    }

    /// <summary>The writes of one advance of <paramref name="date"/>, and the lines it wrote.</summary>
    private sealed class Day(FineractClient client, TimeProvider time, DateOnly date, TextWriter output)
    {
        private List<ListedAccount>? _accounts;

        public int Changes { get; private set; }

        /// <summary>
        /// R10: asks Fineract to post interest on each account that is active and was activated before the date, in the
        /// order of the list. Fineract works out the interest, dates it, and withholds the tax.
        /// </summary>
        public async Task PostInterest()
        {
            var asked = await Ask("postInterest", "post the interest of", account => account.IsPosted(date));
            output.WriteLine($"Asked Fineract to post interest on {asked} accounts, dated {BusinessDates.Text(date)}.");
            Changes++;
        }

        /// <summary>
        /// MG4 R12: asks Fineract to work out the interest of each account that is active, in the order of the list. Its
        /// figure is then as at the date, which is Fineract's business date until the move. No balance changes (LG6 R48),
        /// but for one that was written into Fineract's database (LG6 R83).
        /// </summary>
        public async Task CalculateInterest()
        {
            var asked = await Ask("calculateInterest", "work out the interest of", account => account.Active);
            output.WriteLine($"Asked Fineract to work out the interest of {asked} accounts, as at {BusinessDates.Text(date)}.");
            Changes++;
        }

        /// <summary>Sends an account command, with no body, for each account of the list that is chosen, and gives back how many.</summary>
        private async Task<int> Ask(string command, string what, Func<ListedAccount, bool> chosen)
        {
            var asked = 0;
            foreach (var account in (await Accounts()).Where(chosen))
            {
                await Requests.Write(
                    client,
                    HttpMethod.Post,
                    $"/savingsaccounts/{account.Id}?command={command}",
                    null,
                    (why, inner) => Stopped($"asked Fineract to {what} the account with Fineract's id {account.Id}", why, inner));
                asked++;
            }

            return asked;
        }

        /// <summary>
        /// R10: every account Fineract holds, page after page in the order of their ids, read once in an advance. The ids
        /// are taken from the list and written nowhere.
        /// </summary>
        private async Task<List<ListedAccount>> Accounts()
        {
            if (_accounts is not null)
            {
                return _accounts;
            }

            var accounts = new List<ListedAccount>();
            while (true)
            {
                var page = await Requests.Get(client, $"/savingsaccounts?offset={accounts.Count}&limit={Interest.PageSize}&orderBy=id&sortOrder=ASC");
                var entries = Json.Property(page, "pageItems") is { ValueKind: System.Text.Json.JsonValueKind.Array } items
                    ? items.EnumerateArray().Select(ListedAccount.Read).ToList()
                    : [];
                accounts.AddRange(entries);
                if (entries.Count == 0 || accounts.Count >= (Json.Long(page, "totalFilteredRecords") ?? 0))
                {
                    return _accounts = accounts;
                }
            }
        }

        /// <summary>
        /// R11: starts <c>ACC_RBAL</c>, which Fineract answers before the job has run, then reads it at once and every
        /// half second, for at most 120 seconds, until it is not running and has a run later than <paramref name="before"/>'s.
        /// That run must have ended as a success.
        /// </summary>
        public async Task Job(Job before)
        {
            var path = $"/jobs/short-name/{Tooling.Job.Used}";
            await Requests.Write(client, HttpMethod.Post, $"{path}?command=executeJob", null, (why, inner) => Stopped($"started the job {Tooling.Job.Used}", why, inner));
            var started = time.GetTimestamp();
            while (true)
            {
                Job job;
                try
                {
                    job = Tooling.Job.Read(await Requests.Get(client, path));
                }
                catch (ToolingException exception)
                {
                    throw Stopped($"waited for the job {Tooling.Job.Used}", exception.Message, exception);
                }

                if (!job.Running && job.HasRunAfter(before.Version))
                {
                    if (job.Status != Tooling.Job.Success)
                    {
                        var message = job.ErrorMessage is { } error ? $" Fineract says: {error}" : string.Empty;
                        throw Stopped($"ran the job {Tooling.Job.Used}", $"Its run ended with the status {job.Status ?? "none"}.{message}", null);
                    }

                    output.WriteLine($"Ran the job {Tooling.Job.Used}, {job.Name}: {job.Status}.");
                    Changes++;
                    return;
                }

                if (time.GetElapsedTime(started) >= JobLimit)
                {
                    throw Stopped($"waited for the job {Tooling.Job.Used}", $"Its run had not ended within {JobLimit.TotalSeconds} seconds.", null);
                }

                await Task.Delay(JobInterval, time);
            }
        }

        /// <summary>R12: the last request, which moves Fineract's business date to the day after the date.</summary>
        public async Task Move()
        {
            var next = date.AddDays(1);
            await BusinessDates.Set(client, next, (why, inner) => Stopped(
                $"moved the business date to {BusinessDates.Text(next)}",
                $"{why} If the move took effect, advance {BusinessDates.Text(date)} again finds the date moved and changes nothing.",
                inner));
            output.WriteLine($"Moved Fineract's business date from {BusinessDates.Text(date)} to {BusinessDates.Text(next)}.");
            Changes++;
        }

        /// <summary>R14: a request that was refused or failed stops the advance. Every part is safe to send again.</summary>
        private ToolingException Stopped(string what, string why, Exception? inner) => new(
            $"The advance of {BusinessDates.Text(date)} stopped when it {what}. {why}{Environment.NewLine}" +
            $"The business date has not moved, unless the move was sent. Every part is safe to send again: the way on is advance {BusinessDates.Text(date)} again.",
            inner);
    }
}
