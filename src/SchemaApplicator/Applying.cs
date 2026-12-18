namespace MyBank.SchemaApplicator;

/// <summary>
/// Applies a script set to a database as the owner login (SK2 R11 to R18, ADR 0002 point 20): checks the set
/// against the schema journal, runs each new script in one transaction with its journal row, and last makes
/// sure the module logins have their users and role memberships.
/// </summary>
public static class Applying
{
    /// <summary>How long a run waits for another applying run on the same database, unless given another limit.</summary>
    public static readonly TimeSpan DefaultLockLimit = TimeSpan.FromSeconds(60);

    public static Task<Report> RunAsync(
        string ownerConnectionString,
        ScriptSet scripts,
        Logins logins,
        TimeProvider time,
        TimeSpan? lockLimit = null,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
