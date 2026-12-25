using Microsoft.Data.SqlClient;
using MyBank.Core.Products.Domain;
using MyBank.Testing;

namespace MyBank.Core.Products.Tests.Support;

/// <summary>
/// The row of a product that a transaction of the test's own holds with an update lock, as the module login, until the test lets it go (PE1
/// R19). A change of the rates of that product that is begun meanwhile has looked for a repeat, and waits for the row.
/// </summary>
internal sealed class HeldProduct : IAsyncDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly SqlConnection _connection;
    private readonly TestDatabase _database;

    private HeldProduct(SqlConnection connection, TestDatabase database) => (_connection, _database) = (connection, database);

    public static async Task<HeldProduct> Take(TestDatabase database, ProductCode code)
    {
        var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var take = new SqlCommand("SELECT ProductCode FROM core.Product WITH (UPDLOCK, ROWLOCK, FORCESEEK) WHERE ProductCode = @code", connection, transaction);
        take.Parameters.AddWithValue("@code", code.Value);
        Assert.That(await take.ExecuteScalarAsync(), Is.EqualTo(code.Value), "the test has the row");
        return new HeldProduct(connection, database);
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
