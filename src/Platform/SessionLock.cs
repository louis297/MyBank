using Microsoft.Data.SqlClient;

namespace MyBank.Platform;

/// <summary>
/// An exclusive application lock (<c>sp_getapplock</c>) that a session owns (ADR 0002 points 23 and 38): it outlives the
/// transactions made on its connection, and SQL Server lets it go when the session ends, however that happens. Intake
/// takes one for a feed (CH2 R33), and the payments module one for an instruction (CH4 R20).
/// </summary>
public sealed class SessionLock : IAsyncDisposable
{
    private readonly SqlConnection _connection;
    private readonly string _name;

    private SessionLock(SqlConnection connection, string name)
    {
        _connection = connection;
        _name = name;
    }

    /// <summary>Takes the lock without waiting, on an open connection that the caller holds until it lets the lock go. Null when it is not free.</summary>
    public static async Task<SessionLock?> TryTake(SqlConnection connection, string name, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(
            "DECLARE @result int; EXEC @result = sp_getapplock @Resource = @name, @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = 0; SELECT @result;",
            connection);
        command.Parameters.AddWithValue("@name", name);
        return (int)(await command.ExecuteScalarAsync(cancellationToken))! >= 0 ? new SessionLock(connection, name) : null;
    }

    /// <summary>
    /// Lets the lock go. When that fails, the connection is taken out of the pool, so that SQL Server ends its session
    /// and the lock with it.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await using var command = new SqlCommand("EXEC sp_releaseapplock @Resource = @name, @LockOwner = N'Session';", _connection);
            command.Parameters.AddWithValue("@name", _name);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            SqlConnection.ClearPool(_connection);
        }
    }
}
