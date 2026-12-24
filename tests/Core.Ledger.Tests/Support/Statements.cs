using Microsoft.Data.SqlClient;

namespace MyBank.Core.Ledger.Tests.Support;

/// <summary>Statements that a test sends itself, as the login of a connection string.</summary>
internal static class Statements
{
    /// <summary>The number of the error that SQL Server gives for the statement, or null when it gives none.</summary>
    public static async Task<int?> ErrorOf(string connectionString, string statement)
    {
        try
        {
            await Scalar(connectionString, statement);
            return null;
        }
        catch (SqlException error)
        {
            return error.Number;
        }
    }

    public static async Task<object?> Scalar(string connectionString, string statement)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        return await command.ExecuteScalarAsync();
    }
}
