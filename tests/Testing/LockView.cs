using Microsoft.Data.SqlClient;

namespace MyBank.Testing;

/// <summary>
/// How a test reads SQL Server's view of the locks, <c>sys.dm_tran_locks</c>: as the administrator of the test server, since another login may not
/// see the locks. SQL Server counts a session that reads the view as a user of every database, so it kills the session when another test drops its
/// database at that moment. The view is then read again.
/// </summary>
public static class LockView
{
    private const int AtMost = 10;

    /// <summary>From this class on, an error of SQL Server ends the session.</summary>
    private const int EndsTheSession = 20;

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

        for (var time = 1; ; time++)
        {
            try
            {
                await using var connection = new SqlConnection(server.ConnectionString);
                await connection.OpenAsync();
                return await read(connection);
            }
            catch (SqlException killed) when (killed.Class >= EndsTheSession && time < AtMost)
            {
                await Task.Delay(20);
            }
        }
    }
}
