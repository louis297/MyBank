namespace MyBank.Testing;

/// <summary>
/// The check of the ledger (CL3 R28, ADR 0008 point 50), written once. A test that posts runs it on its database after its own
/// assertions, and with it the check of the history (<see cref="BusinessDateHistory"/>).
/// </summary>
public static class LedgerBooks
{
    /// <summary>
    /// What is wrong with the postings, each as one line that names a posting, or nothing. Each posting has two lines or more, at the
    /// places from 1 with no gap, and balances for each currency; each line is as its GL account is; each posting was booked on a
    /// business date of the core, and counts from no later date; and each reversal has the kind, the value date and the lines of the
    /// posting it names, with the sides exchanged, and names no reversal.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the ledger, whose code it checks.</remarks>
    public static Task<IReadOnlyList<string>> Problems(TestDatabase database) =>
        throw new NotImplementedException();
}
