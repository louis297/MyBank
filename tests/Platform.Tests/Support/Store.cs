using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;

namespace MyBank.Platform.Tests.Support;

/// <summary>Small helpers of the tests over the channel store.</summary>
public static class Store
{
    public static string Account() =>
        string.Create(CultureInfo.InvariantCulture, $"97-{RandomNumberGenerator.GetInt32(10000):D4}-{RandomNumberGenerator.GetInt32(10000000):D7}-{RandomNumberGenerator.GetInt32(1000):D3}");

    public static string Hex() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public static StoreContext Context(string connectionString, TimeSpan? lockTimeout = null) =>
        new(ModuleDatabase.Options<StoreContext>(connectionString, lockTimeout));

    public static async Task<object?> Scalar(string connectionString, string query, params SqlParameter[] parameters)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(query, connection);
        command.Parameters.AddRange(parameters);
        var value = await command.ExecuteScalarAsync();
        return value is DBNull ? null : value;
    }

    public static async Task<int> Execute(string connectionString, string statement, params SqlParameter[] parameters)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(statement, connection);
        command.Parameters.AddRange(parameters);
        return await command.ExecuteNonQueryAsync();
    }

    /// <summary>Writes a feed with plain SQL, past the types, and gives back its id.</summary>
    public static async Task<int> RawFeed(string connectionString, string account, string currency = "NZD", decimal balance = 0m) =>
        (int)(await Scalar(
            connectionString,
            "INSERT INTO channels.Feed (AccountNumber, Currency, StartedAt, StartedBy, LastSequenceNumber, LastStatementBalance, ServingLimit) " +
            "OUTPUT INSERTED.FeedId VALUES (@account, @currency, '2026-12-22T00:00:00+00:00', N'local', 0, @balance, 0)",
            new SqlParameter("@account", account),
            new SqlParameter("@currency", currency),
            new SqlParameter("@balance", balance)))!;
}
