using Microsoft.Data.SqlClient;

namespace MyBank.SchemaApplicator.Tests.Support;

/// <summary>Small helpers for running SQL in a test.</summary>
public static class Sql
{
    /// <summary>A connection string like the given one, with another user, password and database.</summary>
    public static string As(string connectionString, string user, string password, string database) =>
        new SqlConnectionStringBuilder(connectionString)
        {
            UserID = user,
            Password = password,
            InitialCatalog = database,
            Pooling = false,
        }.ConnectionString;

    /// <summary>A connection string like the given one, to another database.</summary>
    public static string To(string connectionString, string database) =>
        new SqlConnectionStringBuilder(connectionString) { InitialCatalog = database }.ConnectionString;

    public static async Task<object?> Scalar(string connectionString, string query, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = Command(connection, query, parameters);
        var value = await command.ExecuteScalarAsync();
        return value is DBNull ? null : value;
    }

    public static async Task Execute(string connectionString, string statement, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = Command(connection, statement, parameters);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Every row of a query, each as its columns' values turned into text.</summary>
    public static async Task<IReadOnlyList<string>> Rows(string connectionString, string query, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = Command(connection, query, parameters);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            var values = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
            {
                values[i] = reader.IsDBNull(i) ? "NULL" : Text(reader.GetValue(i));
            }

            rows.Add(string.Join(" | ", values));
        }

        return rows;
    }

    /// <summary>True when the connection string logs in.</summary>
    public static async Task<bool> LogsIn(string connectionString)
    {
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();
            return true;
        }
        catch (SqlException)
        {
            return false;
        }
    }

    /// <summary>Runs a statement and gives back SQL Server's error number, or null when it succeeded.</summary>
    public static async Task<int?> ErrorOf(string connectionString, string statement)
    {
        try
        {
            await Execute(connectionString, statement);
            return null;
        }
        catch (SqlException error)
        {
            return error.Number;
        }
    }

    private static SqlCommand Command(SqlConnection connection, string text, (string Name, object Value)[] parameters)
    {
        var command = new SqlCommand(text, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return command;
    }

    private static string Text(object value) => value switch
    {
        byte[] bytes => Convert.ToHexString(bytes),
        DateTime time => time.ToString("O"),
        DateTimeOffset time => time.ToString("O"),
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
    };
}
