using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// The row of a series that a transaction of the test's own holds with an update lock, as the module login, until the test lets it go
/// (CL2 R14). Every opening of the series that is begun meanwhile has looked for a repeat, and waits for the row.
/// </summary>
public sealed class HeldSeries : IAsyncDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly SqlConnection _connection;
    private readonly TestDatabase _database;

    private HeldSeries(SqlConnection connection, TestDatabase database) => (_connection, _database) = (connection, database);

    public static async Task<HeldSeries> Take(TestDatabase database, string series)
    {
        var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var take = new SqlCommand("SELECT Taken FROM core.NumberSeries WITH (UPDLOCK, ROWLOCK, FORCESEEK) WHERE Series = @series", connection, transaction);
        take.Parameters.AddWithValue("@series", series);
        Assert.That(await take.ExecuteScalarAsync(), Is.Not.Null, "the test has the row");
        return new HeldSeries(connection, database);
    }

    /// <summary>Waits until so many requests for a row wait in the test's database. It asks SQL Server, and lets no fixed time pass.</summary>
    public async Task UntilWaiting(int count)
    {
        var until = DateTime.UtcNow + Limit;
        while (await Waiting() != count)
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(until), $"{count} requests for the row never waited at once");
            await Task.Delay(20);
        }
    }

    /// <summary>How many requests for a row wait now, read as the administrator of the test server.</summary>
    public async Task<int> Waiting()
    {
        await using var connection = new SqlConnection((await TestRun.Server()).AdministratorConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'KEY' AND resource_database_id = DB_ID(@database) AND request_status = 'WAIT'", connection);
        command.Parameters.AddWithValue("@database", _database.Name);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Closing the connection rolls its transaction back, which lets the row go.</summary>
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
