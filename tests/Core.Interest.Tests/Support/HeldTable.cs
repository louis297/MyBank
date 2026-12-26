using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Core.Interest.Tests.Support;

/// <summary>
/// A table that a transaction of the test's own holds, as the owner login, until the test lets it go. What reads it goes on, and what writes it waits: a use case
/// is held open after it has read, and before it writes.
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
        ArgumentNullException.ThrowIfNull(database);
        var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var take = new SqlCommand($"SELECT COUNT(*) FROM {table} WITH (TABLOCKX, HOLDLOCK)", connection, transaction);
        await take.ExecuteScalarAsync();
        return new HeldTable(connection, database, table);
    }

    /// <summary>Waits until each of these waits to write the table. It asks SQL Server, and lets no fixed time pass.</summary>
    /// <param name="asked">What was begun, and is to wait: none of it may end meanwhile.</param>
    public async Task UntilWaiting(params Task[] asked)
    {
        var until = DateTime.UtcNow + Limit;
        while (await Waiting() != asked.Length)
        {
            Assert.That(asked.Count(task => task.IsCompleted), Is.Zero, "what was to wait for the table has ended");
            Assert.That(DateTime.UtcNow, Is.LessThan(until), $"{asked.Length} writes of {_table} never waited at once");
            await Task.Delay(20);
        }
    }

    private Task<int> Waiting() => LockView.Read(
        async connection =>
        {
            await using var command = new SqlCommand(
                "SELECT COUNT(DISTINCT request_session_id) FROM sys.dm_tran_locks " +
                "WHERE resource_type = 'OBJECT' AND resource_database_id = DB_ID() AND resource_associated_entity_id = OBJECT_ID(@table) AND request_status = 'WAIT'",
                connection);
            command.Parameters.AddWithValue("@table", _table);
            return (int)(await command.ExecuteScalarAsync())!;
        },
        within: _database);

    /// <summary>Closing the connection rolls its transaction back, which lets the table go.</summary>
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
