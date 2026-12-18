namespace MyBank.SchemaApplicator;

/// <summary>
/// Creates what is missing on a server: the four logins and the database with its settings and owner
/// (SK2 R7 to R10, ADR 0002 point 12). A database that exists is checked and never changed.
/// </summary>
public static class Provisioning
{
    /// <summary>The collation of the bank's database (ADR 0002 point 8).</summary>
    public const string Collation = "Latin1_General_100_CI_AS_SC";

    /// <summary>How long a run waits for another provisioning run on the same server.</summary>
    public static readonly TimeSpan LockLimit = TimeSpan.FromSeconds(60);

    public static Task<Report> RunAsync(
        string administratorConnectionString,
        string database,
        Logins logins,
        LoginPasswords passwords,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
