namespace MyBank.Testing;

/// <summary>
/// The check of the runs of EOD (PE3 R30), written once. A test that makes a run, or that moves a business date on by the fixture, runs it on its
/// database after its own assertions, beside the check of the history (<see cref="BusinessDateHistory"/>), that of the ledger
/// (<see cref="LedgerBooks"/>) and that of the subledger (<see cref="SubledgerBooks"/>).
/// </summary>
public static class EodRuns
{
    /// <summary>
    /// What is wrong with the record of the runs that the database does not refuse, each as one line that names a business date and a step, or
    /// nothing. Each step that began for a date that is closed has ended. The proof step is the last of its date that began. One that ended has the
    /// proof run of its date, made on that date, asked for by <c>eod</c>, with as many things that differ as the step counted. And every proof run
    /// of EOD's belongs to a proof step.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the code that it checks.</remarks>
    public static Task<IReadOnlyList<string>> Problems(TestDatabase database) => throw new NotImplementedException();
}
