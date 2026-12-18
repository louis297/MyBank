namespace MyBank.SchemaApplicator;

/// <summary>
/// Drops the database and builds it again, on the local machine only (SK2 R21, ADR 0002 point 37): under the
/// provisioning lock it ends every connection to the database and drops it, then provisions, then applies.
/// It drops no login.
/// </summary>
public static class Reset
{
    /// <summary>Resets the database that the owner's connection string names.</summary>
    public static async Task<Report> RunAsync(
        string administratorConnectionString,
        string ownerConnectionString,
        Logins logins,
        LoginPasswords passwords,
        ScriptSet scripts,
        TimeProvider time,
        CancellationToken cancellationToken = default)
    {
        var database = SqlServer.DatabaseOf(ownerConnectionString);
        var report = new Report();

        await using var connection = await SqlServer.Open(administratorConnectionString, "master", cancellationToken);
        await Provisioning.TakeLock(connection, cancellationToken);

        var exists = await SqlServer.Scalar(
            connection, "SELECT 1 FROM sys.databases WHERE name = @name", cancellationToken, ("@name", database));
        if (exists is not null)
        {
            var quoted = SqlServer.Quote(database);
            await SqlServer.Execute(connection, $"ALTER DATABASE {quoted} SET SINGLE_USER WITH ROLLBACK IMMEDIATE", cancellationToken);
            await SqlServer.Execute(connection, $"DROP DATABASE {quoted}", cancellationToken);
            report.Add($"dropped the database {database}");
        }

        report.AddRange(await Provisioning.RunLocked(connection, database, logins, passwords, cancellationToken));
        report.AddRange(await Applying.RunAsync(ownerConnectionString, scripts, logins, time, cancellationToken: cancellationToken));
        return report;
    }
}
