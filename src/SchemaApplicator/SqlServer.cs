using Microsoft.Data.SqlClient;

namespace MyBank.SchemaApplicator;

/// <summary>Plumbing shared by provisioning, applying and reset.</summary>
internal static class SqlServer
{
    /// <summary>
    /// Opens a connection that is not pooled, so that a lock owned by its session ends when it is closed.
    /// </summary>
    public static async Task<SqlConnection> Open(string connectionString, string? database, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { Pooling = false };
        if (database is not null)
        {
            builder.InitialCatalog = database;
        }

        var connection = new SqlConnection(builder.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>The database named in a connection string.</summary>
    public static string DatabaseOf(string connectionString) =>
        new SqlConnectionStringBuilder(connectionString).InitialCatalog;

    /// <summary>A name in brackets, as QUOTENAME gives it.</summary>
    public static string Quote(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    /// <summary>A string literal, as QUOTENAME with a single quote gives it.</summary>
    public static string Literal(string text) => "N'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";

    public static SqlCommand Command(SqlConnection connection, string text, SqlTransaction? transaction = null) =>
        new(text, connection, transaction) { CommandTimeout = 0 };

    /// <summary>
    /// Takes an exclusive application lock owned by the connection's session. Gives back false when the lock
    /// was not free within the limit.
    /// </summary>
    public static async Task<bool> TakeLock(SqlConnection connection, string resource, TimeSpan limit, CancellationToken cancellationToken)
    {
        await using var command = Command(connection, """
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = @timeout;
            SELECT @result;
            """);
        command.Parameters.AddWithValue("@resource", resource);
        command.Parameters.AddWithValue("@timeout", (int)limit.TotalMilliseconds);
        var result = (int)(await command.ExecuteScalarAsync(cancellationToken))!;
        return result >= 0;
    }

    public static async Task Execute(SqlConnection connection, string statement, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, statement);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<object?> Scalar(SqlConnection connection, string query, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = Command(connection, query);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is DBNull ? null : result;
    }
}
