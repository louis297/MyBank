using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// A table that a transaction of the test's own holds as the owner login, as one that changes the table holds it, until the test lets it go
/// (CL6 R11). A picture takes no lock on a row and waits for none. It waits for this one alone, so a test can hold it open where it reads the table.
/// </summary>
public sealed class HeldTable : IAsyncDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly SqlConnection _connection;
    private readonly TestDatabase _database;
    private readonly string _table;

    private HeldTable(SqlConnection connection, TestDatabase database, string table) => (_connection, _database, _table) = (connection, database, table);

    public static async Task<HeldTable> Take(TestDatabase database, string table)
    {
        var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var take = new SqlCommand($"ALTER TABLE {table} SET (LOCK_ESCALATION = TABLE)", connection, transaction);
        await take.ExecuteNonQueryAsync();
        return new HeldTable(connection, database, table);
    }

    /// <summary>Waits until one request for the table waits. It asks SQL Server, and lets no fixed time pass.</summary>
    /// <param name="asked">What was begun, and is to wait: it may not end meanwhile.</param>
    public async Task UntilOneWaits(Task asked)
    {
        var until = DateTime.UtcNow + Limit;
        while (await Waiting() == 0)
        {
            Assert.That(asked.IsCompleted, Is.False, "what was to wait for the table has ended");
            Assert.That(DateTime.UtcNow, Is.LessThan(until), "no request for the table ever waited");
            await Task.Delay(20);
        }
    }

    private async Task<int> Waiting()
    {
        // Read as the administrator of the test server: another login may not see the locks. The object is given by its id, since its name is behind the lock.
        await using var connection = new SqlConnection((await TestRun.Server()).AdministratorConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'OBJECT' AND resource_database_id = DB_ID(@database) AND request_status = 'WAIT'", connection);
        command.Parameters.AddWithValue("@database", _database.Name);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Closing the connection rolls its transaction back, which leaves the table as it was and lets it go.</summary>
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
