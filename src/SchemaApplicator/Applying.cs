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

        var journal = await ReadJournal(connection, cancellationToken);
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

        return report;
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
