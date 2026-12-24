using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Platform.Tests.Support;

/// <summary>What SQL Server says of an application lock, read as the administrator of the test server (CL1 R32).</summary>
public static class Locks
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>Waits until so many requests for the lock wait. It asks SQL Server, and lets no fixed time pass.</summary>
    public static async Task UntilWaiting(TestDatabase database, string name, int count)
    {
        var until = DateTime.UtcNow + Limit;
        while (await Waiting(database, name) != count)
        {
            Assert.That(DateTime.UtcNow, Is.LessThan(until), $"{count} requests for the lock {name} never waited at once");
            await Task.Delay(20);
        }
    }

    /// <summary>How many requests for the lock wait now.</summary>
    public static async Task<int> Waiting(TestDatabase database, string name)
    {
        await using var connection = new SqlConnection((await TestRun.Server()).AdministratorConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' AND resource_database_id = DB_ID(@database) " +
            "AND request_status = 'WAIT' AND resource_description LIKE '%' + @name + '%'",
            connection);
        command.Parameters.AddWithValue("@database", database.Name);
        command.Parameters.AddWithValue("@name", name[..Math.Min(32, name.Length)]);
        return (int)(await command.ExecuteScalarAsync())!;
    }
}
