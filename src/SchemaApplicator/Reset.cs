namespace MyBank.SchemaApplicator;

/// <summary>
/// Drops the database and builds it again, on the local machine only (SK2 R21, ADR 0002 point 37): under the
/// provisioning lock it ends every connection to the database and drops it, then provisions, then applies.
/// It drops no login.
/// </summary>
public static class Reset
{
    /// <summary>Resets the database that the owner's connection string names.</summary>
    public static Task<Report> RunAsync(
        string administratorConnectionString,
        string ownerConnectionString,
        Logins logins,
        LoginPasswords passwords,
        ScriptSet scripts,
        TimeProvider time,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}
