using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace MyBank.Testing;

/// <summary>
/// The check of the runs of EOD (PE3 R30, PE5 R21), written once. A test that makes a run, or that moves a business date on by the fixture, runs it on its
/// database after its own assertions, beside the check of the history (<see cref="BusinessDateHistory"/>), that of the ledger
/// (<see cref="LedgerBooks"/>) and that of the subledger (<see cref="SubledgerBooks"/>).
/// </summary>
public static class EodRuns
{
    /// <summary>The name of the proof step (PE3 R19).</summary>
    private const string ProofStep = "proveBooks";

    /// <summary>The name of the dormancy step (PE5 R11).</summary>
    private const string DormancyStep = "makeDormant";

    /// <summary>How the request id of a proof run of EOD's begins. The business date follows, as yyyy-MM-dd.</summary>
    private const string ProofRequest = "EOD-PROOF-";

    /// <summary>
    /// What is wrong with the record of the runs that the database does not refuse, each as one line that names a business date and a step, or
    /// nothing. Each step that began for a date that is closed has ended. The proof step is the last of its date that began. One that ended has the
    /// proof run of its date, made on that date, asked for by <c>eod</c>, with as many things that differ as the step counted. Every proof run
    /// of EOD's belongs to a proof step. And a dormancy step that ended counted the changes of state that <c>eod</c> asked for on its date.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the code that it checks.</remarks>
    public static async Task<IReadOnlyList<string>> Problems(TestDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Snapshot);

        var steps = await Rows(
            "SELECT begun.BusinessDate, begun.Step, ended.Counted, CASE WHEN closed.BusinessDate IS NULL THEN 0 ELSE 1 END " +
            "FROM core.EodStepBegun AS begun LEFT JOIN core.EodStepEnded AS ended ON ended.EodStepId = begun.EodStepId " +
            "LEFT JOIN core.BusinessDateChange AS closed ON closed.BusinessDate = begun.BusinessDate AND closed.State = N'closed' ORDER BY begun.EodStepId",
            row => new Step(row.GetFieldValue<DateOnly>(0), row.GetString(1), row.IsDBNull(2) ? null : row.GetInt64(2), row.GetInt32(3) == 1),
            connection,
            transaction);
        var proofRuns = await Rows(
            "SELECT RequestId, RunOn, RunBy, CAST(UnbalancedCurrencies AS bigint) + DifferingGlAccounts + DifferingAccounts FROM core.ProofRun WHERE RequestId LIKE N'EOD-%' ORDER BY ProofRunId",
            row => new ProofRun(row.GetString(0), row.GetFieldValue<DateOnly>(1), row.GetString(2), row.GetInt64(3)),
            connection,
            transaction);

        var madeDormant = (await Rows(
            "SELECT ChangedOn, COUNT_BIG(*) FROM core.AccountStateChange WHERE ChangedBy = N'eod' GROUP BY ChangedOn",
            row => (On: row.GetFieldValue<DateOnly>(0), Count: row.GetInt64(1)),
            connection,
            transaction)).ToDictionary(its => its.On, its => its.Count);

        var ofRequest = proofRuns.ToDictionary(run => run.Request, StringComparer.Ordinal);
        var proved = steps.Where(step => step.Name == ProofStep).Select(step => step.Date).ToHashSet();
        return
        [
            .. steps.GroupBy(step => step.Date).SelectMany(ofADate => OfADate([.. ofADate], ofRequest)),
            .. proofRuns.SelectMany(run => OfAProofRun(run, proved)),
            .. steps.Where(step => step is { Name: DormancyStep, Counted: not null } && step.Counted != madeDormant.GetValueOrDefault(step.Date))
                .Select(step => $"{step.At}: it counted {step.Counted}, and eod asked for {madeDormant.GetValueOrDefault(step.Date)} of the changes of state of that date."),
        ];
    }

    /// <param name="steps">The steps of one business date, in the order in which they began.</param>
    /// <param name="proofRuns">The proof runs of EOD's, by request id.</param>
    private static IEnumerable<string> OfADate(IReadOnlyList<Step> steps, Dictionary<string, ProofRun> proofRuns)
    {
        foreach (var step in steps.Where(step => step is { Counted: null, IsOfAClosedDate: true }))
        {
            yield return $"{step.At}: it began and did not end, and the date is closed.";
        }

        foreach (var after in steps.SkipWhile(step => step.Name != ProofStep).Skip(1))
        {
            yield return $"{(after with { Name = ProofStep }).At}: it began before the step {after.Name}.";
        }

        if (steps.FirstOrDefault(step => step is { Name: ProofStep, Counted: not null }) is not { } proof)
        {
            yield break;
        }

        var request = ProofRequest + Text(proof.Date);
        if (!proofRuns.TryGetValue(request, out var run))
        {
            yield return $"{proof.At}: it ended, and no proof run has the request id {request}.";
            yield break;
        }

        if (run.On != proof.Date)
        {
            yield return $"{proof.At}: its proof run was made on {Text(run.On)}.";
        }

        if (run.By != "eod")
        {
            yield return $"{proof.At}: its proof run was asked for by {run.By}.";
        }

        if (run.Found != proof.Counted)
        {
            yield return $"{proof.At}: it counted {proof.Counted}, and its proof run found {run.Found} things that differ.";
        }
    }

    /// <param name="run">A proof run of EOD's.</param>
    /// <param name="proved">The business dates for which the proof step began.</param>
    private static IEnumerable<string> OfAProofRun(ProofRun run, HashSet<DateOnly> proved)
    {
        if (!run.Request.StartsWith(ProofRequest, StringComparison.Ordinal)
            || !DateOnly.TryParseExact(run.Request[ProofRequest.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            yield return $"the proof run {run.Request}: no step of EOD asks for one under this request id.";
        }
        else if (!proved.Contains(date))
        {
            yield return $"the step {ProofStep} of {Text(date)}: it did not begin, and there is a proof run {run.Request}.";
        }
    }

    private static async Task<List<T>> Rows<T>(string query, Func<SqlDataReader, T> read, SqlConnection connection, SqlTransaction transaction)
    {
        await using var command = new SqlCommand(query, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<T>();
        while (await reader.ReadAsync())
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <param name="Date">The business date that it is a step of.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Counted">What it counted, or null when it has not ended.</param>
    /// <param name="IsOfAClosedDate">Whether its business date is closed.</param>
    private sealed record Step(DateOnly Date, string Name, long? Counted, bool IsOfAClosedDate)
    {
        public string At => $"the step {Name} of {Text(Date)}";
    }

    private sealed record ProofRun(string Request, DateOnly On, string By, long Found);
}
