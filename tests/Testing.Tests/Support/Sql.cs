using Microsoft.Data.SqlClient;

namespace MyBank.Testing.Tests.Support;

public static class Sql
{
    /// <summary>Runs a query that returns one value.</summary>
    public static async Task<object?> Scalar(string connectionString, string query)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        var value = await command.ExecuteScalarAsync();
        return value is DBNull ? null : value;
    }
}
