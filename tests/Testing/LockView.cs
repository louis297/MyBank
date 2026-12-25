using Microsoft.Data.SqlClient;

namespace MyBank.Testing;

/// <summary>
/// How a test reads SQL Server's view of the locks, <c>sys.dm_tran_locks</c>: as the administrator of the test server, since another login may not
/// see the locks.
/// </summary>
public static class LockView
{
    /// <summary>Reads the view on a connection of its own.</summary>
    /// <param name="read">Reads it. It changes nothing, since it may be run more than once.</param>
    /// <param name="within">The test database in which it is read. None is the server's own.</param>
    public static async Task<T> Read<T>(Func<SqlConnection, Task<T>> read, TestDatabase? within = null)
    {
        ArgumentNullException.ThrowIfNull(read);
        var server = new SqlConnectionStringBuilder((await TestRun.Server()).AdministratorConnectionString);
        if (within is not null)
        {
            server.InitialCatalog = within.Name;
        }

        await using var connection = new SqlConnection(server.ConnectionString);
        await connection.OpenAsync();
        return await read(connection);
    }
}
