namespace MyBank.Testing;

/// <summary>
/// The check of interest (PE2 R37, ADR 0009 point 43), written once. A test that closes a business date, asks for an interest payment or closes an account
/// runs it on its database after its own assertions, beside the check of the history (<see cref="BusinessDateHistory"/>), that of the ledger
/// (<see cref="LedgerBooks"/>), that of the subledger (<see cref="SubledgerBooks"/>), that of the products (<see cref="ProductBooks"/>) and that of the runs
/// (<see cref="EodRuns"/>).
/// </summary>
public static class InterestBooks
{
    /// <summary>
    /// What is wrong with the interest that the database does not refuse, each as one line that names an account, a posting, a product or a GL account, or
    /// nothing.
    /// </summary>
    /// <remarks>It reads the tables itself, in one SNAPSHOT transaction, and not through the code that it checks. It rounds by Primitives.</remarks>
    public static Task<IReadOnlyList<string>> Problems(TestDatabase database) => throw new NotImplementedException();
}
