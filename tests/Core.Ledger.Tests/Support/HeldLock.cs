using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>An application lock that a transaction of the test's own holds, until the test lets it go (CL1 R32).</summary>
public sealed class HeldLock : IAsyncDisposable
{
    private readonly SqlConnection _connection;

    private HeldLock(SqlConnection connection) => _connection = connection;

    public static async Task<HeldLock> Take(TestDatabase database, string name, string mode)
    {
        var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var take = new SqlCommand(
            "DECLARE @result int; EXEC @result = sp_getapplock @Resource = @name, @LockMode = @mode, @LockOwner = N'Transaction', @LockTimeout = 30000; SELECT @result;", connection, transaction);
        take.Parameters.AddWithValue("@name", name);
        take.Parameters.AddWithValue("@mode", mode);
        Assert.That(await take.ExecuteScalarAsync(), Is.GreaterThanOrEqualTo(0), "the test has the lock");
        return new HeldLock(connection);
    }

    /// <summary>Closing the connection rolls its transaction back, which lets the lock go.</summary>
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
