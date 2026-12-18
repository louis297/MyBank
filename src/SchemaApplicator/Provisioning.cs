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

    /// <summary>The application lock in master that keeps provisioning runs and resets apart (SK2 R10).</summary>
    internal const string LockResource = "MyBank.SchemaApplicator.Provisioning";

    public static async Task<Report> RunAsync(
        string administratorConnectionString,
        string database,
        Logins logins,
        LoginPasswords passwords,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await SqlServer.Open(administratorConnectionString, "master", cancellationToken);
        await TakeLock(connection, cancellationToken);
        return await RunLocked(connection, database, logins, passwords, cancellationToken);
    }

    internal static async Task TakeLock(Microsoft.Data.SqlClient.SqlConnection connection, CancellationToken cancellationToken)
    {
        if (!await SqlServer.TakeLock(connection, LockResource, LockLimit, cancellationToken))
        {
            throw new SchemaApplicatorException(
                $"another provisioning run held the server's lock for more than {LockLimit.TotalSeconds:0} seconds; nothing was changed");
        }
    }

    /// <summary>Provisions on a connection to master that holds the lock.</summary>
    internal static async Task<Report> RunLocked(
        Microsoft.Data.SqlClient.SqlConnection connection,
        string database,
        Logins logins,
        LoginPasswords passwords,
        CancellationToken cancellationToken)
    {
        var report = new Report();

        foreach (var (login, password) in logins.All.Zip(passwords.All))
        {
            var exists = await SqlServer.Scalar(
                connection, "SELECT 1 FROM sys.server_principals WHERE name = @name", cancellationToken, ("@name", login));
            if (exists is null)
            {
                await SqlServer.Execute(
                    connection,
                    $"CREATE LOGIN {SqlServer.Quote(login)} WITH PASSWORD = {SqlServer.Literal(password)}, DEFAULT_DATABASE = master",
                    cancellationToken);
                report.Add($"created the login {login}");
            }
        }

        var databaseExists = await SqlServer.Scalar(
            connection, "SELECT 1 FROM sys.databases WHERE name = @name", cancellationToken, ("@name", database));
        if (databaseExists is null)
        {
            var quoted = SqlServer.Quote(database);
            await SqlServer.Execute(connection, $"CREATE DATABASE {quoted} COLLATE {Collation}", cancellationToken);
            await SqlServer.Execute(connection, $"ALTER DATABASE {quoted} SET READ_COMMITTED_SNAPSHOT ON", cancellationToken);
            await SqlServer.Execute(connection, $"ALTER DATABASE {quoted} SET ALLOW_SNAPSHOT_ISOLATION ON", cancellationToken);
            await SqlServer.Execute(connection, $"ALTER DATABASE {quoted} SET RECOVERY SIMPLE", cancellationToken);
            await SqlServer.Execute(connection, $"ALTER AUTHORIZATION ON DATABASE::{quoted} TO {SqlServer.Quote(logins.Owner)}", cancellationToken);
            report.Add($"created the database {database}");
            return report;
        }

        var differences = await Differences(connection, database, logins.Owner, cancellationToken);
        if (differences.Count > 0)
        {
            throw new SchemaApplicatorException(differences);
        }

        return report;
    }

    private static async Task<IReadOnlyList<string>> Differences(
        Microsoft.Data.SqlClient.SqlConnection connection, string database, string owner, CancellationToken cancellationToken)
    {
        await using var command = SqlServer.Command(connection, """
            SELECT collation_name, is_read_committed_snapshot_on, snapshot_isolation_state,
                   recovery_model_desc, SUSER_SNAME(owner_sid)
            FROM sys.databases WHERE name = @name
            """);
        command.Parameters.AddWithValue("@name", database);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);

        var differences = new List<string>();
        var collation = reader.IsDBNull(0) ? "(none)" : reader.GetString(0);
        if (!string.Equals(collation, Collation, StringComparison.Ordinal))
        {
            differences.Add($"the database {database} has the collation {collation}, not {Collation}");
        }

        if (!reader.GetBoolean(1))
        {
            differences.Add($"the database {database} has READ_COMMITTED_SNAPSHOT off, not on");
        }

        if (reader.GetByte(2) != 1)
        {
            differences.Add($"the database {database} has ALLOW_SNAPSHOT_ISOLATION off, not on");
        }

        var recovery = reader.GetString(3);
        if (!string.Equals(recovery, "SIMPLE", StringComparison.Ordinal))
        {
            differences.Add($"the database {database} has the recovery model {recovery}, not SIMPLE");
        }

        var actualOwner = reader.IsDBNull(4) ? "(unknown)" : reader.GetString(4);
        if (!string.Equals(actualOwner, owner, StringComparison.Ordinal))
        {
            differences.Add($"the database {database} has the owner {actualOwner}, not {owner}");
        }

        return differences;
    }
}
