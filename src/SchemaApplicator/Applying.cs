using System.Text;
using Microsoft.Data.SqlClient;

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

    /// <summary>The application lock in the database that keeps two applying runs apart (SK2 R15).</summary>
    internal const string LockResource = "MyBank.SchemaApplicator.Applying";

    /// <summary>The role every module login is a member of, which may read the schema journal (SK2 R19).</summary>
    private const string JournalReader = "schema_journal_reader";

    /// <summary>SQL Server's error when CREATE USER names a login the server does not have.</summary>
    private const int NoSuchLogin = 15007;

    private const string CreateJournal = """
        CREATE TABLE dbo.SchemaJournal
        (
            Number int NOT NULL CONSTRAINT PK_SchemaJournal PRIMARY KEY,
            Name nvarchar(100) NOT NULL,
            Hash binary(32) NOT NULL,
            AppliedAt datetimeoffset NOT NULL
        );
        """;

    public static async Task<Report> RunAsync(
        string ownerConnectionString,
        ScriptSet scripts,
        Logins logins,
        TimeProvider time,
        TimeSpan? lockLimit = null,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await SqlServer.Open(ownerConnectionString, database: null, cancellationToken);
        var report = new Report();

        var limit = lockLimit ?? DefaultLockLimit;
        if (!await SqlServer.TakeLock(connection, LockResource, limit, cancellationToken))
        {
            throw new SchemaApplicatorException(
                $"another run held the applying lock on the database for more than {limit.TotalSeconds:0.###} seconds; nothing was changed");
        }

        var journal = await ReadJournal(connection, cancellationToken);
        var problems = Check(scripts, journal);
        if (problems.Count > 0)
        {
            throw new SchemaApplicatorException(problems);
        }

        var highest = journal.Count == 0 ? 0 : journal.Max(row => row.Number);
        var newScripts = scripts.Where(script => script.Number > highest).OrderBy(script => script.Number).ToList();

        if (newScripts.Count > 0 && journal is MissingJournal)
        {
            await SqlServer.Execute(connection, CreateJournal, cancellationToken);
        }

        foreach (var script in newScripts)
        {
            await ApplyOne(connection, script, time, cancellationToken);
            report.Add($"applied {script.FileName}");
        }

        report.AddRange(await EnsureUsers(connection, logins, cancellationToken));
        return report;
    }

    /// <summary>
    /// SK2 R12: the set is in order, and the journal is its beginning: rows for the scripts numbered 1 to k, each
    /// with the same file name and hash. Gives back one line for each thing that differs.
    /// </summary>
    private static List<string> Check(ScriptSet scripts, IReadOnlyList<JournalRow> journal)
    {
        var problems = scripts.OrderProblems().Select(problem => $"the script set is not in order: {problem}").ToList();

        var byNumber = scripts.Where(script => script.Number is not null)
            .GroupBy(script => script.Number!.Value)
            .ToDictionary(group => group.Key, group => group.First());
        var rows = journal.ToDictionary(row => row.Number);
        var highest = journal.Count == 0 ? 0 : journal.Max(row => row.Number);

        for (var number = 1; number <= highest; number++)
        {
            byNumber.TryGetValue(number, out var script);
            if (!rows.TryGetValue(number, out var row))
            {
                problems.Add(
                    $"the journal has no row numbered {number}, though it has rows above it; the set holds {script?.FileName ?? "no script of that number"}");
                continue;
            }

            if (script is null)
            {
                problems.Add($"the journal holds {row.Name}, numbered {number}, and the set has no script of that number");
            }
            else if (!string.Equals(script.FileName, row.Name, StringComparison.Ordinal))
            {
                problems.Add($"script {number}: the journal holds the name {row.Name}, the set holds {script.FileName}");
            }
            else if (!script.Hash.AsSpan().SequenceEqual(row.Hash))
            {
                problems.Add(
                    $"{script.FileName}: the journal holds the hash {Convert.ToHexString(row.Hash)}, the set holds {Convert.ToHexString(script.Hash)}");
            }
        }

        foreach (var row in journal.Where(row => row.Number < 1))
        {
            problems.Add($"the journal holds {row.Name}, numbered {row.Number}, which no script can have");
        }

        return problems;
    }

    private static async Task ApplyOne(SqlConnection connection, Script script, TimeProvider time, CancellationToken cancellationToken)
    {
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        foreach (var batch in Batches.Split(TextOf(script)))
        {
            try
            {
                await using var command = SqlServer.Command(connection, batch.Text, transaction);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (SqlException error)
            {
                await RollBack(transaction);
                throw new SchemaApplicatorException(
                    $"{script.FileName}: the batch that begins on line {batch.Line} failed with SQL Server error {error.Number}: {error.Message}; " +
                    "the script was rolled back and no later script was run");
            }
        }

        await using (var insert = SqlServer.Command(
            connection,
            "INSERT INTO dbo.SchemaJournal (Number, Name, Hash, AppliedAt) VALUES (@number, @name, @hash, @appliedAt)",
            transaction))
        {
            insert.Parameters.AddWithValue("@number", script.Number!.Value);
            insert.Parameters.AddWithValue("@name", script.FileName);
            insert.Parameters.AddWithValue("@hash", script.Hash);
            insert.Parameters.AddWithValue("@appliedAt", time.GetUtcNow().ToUniversalTime());
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// SK2 R17: each module login has a user named as the login, a member of its module's role and of
    /// schema_journal_reader. Creates only what is missing. Fails, naming each login, when the server lacks one.
    /// </summary>
    private static async Task<IReadOnlyList<string>> EnsureUsers(SqlConnection connection, Logins logins, CancellationToken cancellationToken)
    {
        var entries = new List<string>();
        var missing = new List<string>();
        var modules = new[]
        {
            (Login: logins.Core, Role: "core_module"),
            (Login: logins.Channels, Role: "channels_module"),
            (Login: logins.Payments, Role: "payments_module"),
        };

        foreach (var (login, role) in modules)
        {
            var userExists = await SqlServer.Scalar(
                connection, "SELECT 1 FROM sys.database_principals WHERE name = @name AND type = 'S'", cancellationToken, ("@name", login));
            if (userExists is null)
            {
                try
                {
                    await SqlServer.Execute(connection, $"CREATE USER {SqlServer.Quote(login)} FOR LOGIN {SqlServer.Quote(login)}", cancellationToken);
                }
                catch (SqlException error) when (error.Number == NoSuchLogin)
                {
                    missing.Add(login);
                    continue;
                }

                entries.Add($"created the user {login}");
            }

            foreach (var memberOf in new[] { role, JournalReader })
            {
                var isMember = await SqlServer.Scalar(connection, """
                    SELECT 1 FROM sys.database_role_members
                    WHERE role_principal_id = DATABASE_PRINCIPAL_ID(@role) AND member_principal_id = DATABASE_PRINCIPAL_ID(@member)
                    """, cancellationToken, ("@role", memberOf), ("@member", login));
                if (isMember is null)
                {
                    await SqlServer.Execute(
                        connection, $"ALTER ROLE {SqlServer.Quote(memberOf)} ADD MEMBER {SqlServer.Quote(login)}", cancellationToken);
                    entries.Add($"added {login} to {memberOf}");
                }
            }
        }

        if (missing.Count > 0)
        {
            throw new SchemaApplicatorException(missing
                .Select(login => $"the server has no login {login}, so it has no user in the database; the scripts applied stay applied")
                .ToList());
        }

        return entries;
    }

    private static async Task RollBack(SqlTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync();
        }
        catch (InvalidOperationException)
        {
            // SQL Server already ended the transaction.
        }
    }

    /// <summary>The text of a script: its bytes read as UTF-8, without a byte order mark.</summary>
    internal static string TextOf(Script script) => new UTF8Encoding(false).GetString(script.Bytes).TrimStart('\uFEFF');

    private static async Task<IReadOnlyList<JournalRow>> ReadJournal(SqlConnection connection, CancellationToken cancellationToken)
    {
        if (await SqlServer.Scalar(connection, "SELECT OBJECT_ID(N'dbo.SchemaJournal', N'U')", cancellationToken) is null)
        {
            return new MissingJournal();
        }

        var rows = new List<JournalRow>();
        await using var command = SqlServer.Command(connection, "SELECT Number, Name, Hash FROM dbo.SchemaJournal ORDER BY Number");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new JournalRow(reader.GetInt32(0), reader.GetString(1), (byte[])reader.GetValue(2)));
        }

        return rows;
    }

    private sealed record JournalRow(int Number, string Name, byte[] Hash);

    /// <summary>The journal of a database that has no journal table: empty.</summary>
    private sealed class MissingJournal : List<JournalRow>;
}
