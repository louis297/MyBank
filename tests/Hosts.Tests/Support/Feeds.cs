using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Hosts.Tests.Support;

/// <summary>A feed as the channel store holds it.</summary>
internal sealed record FeedRow(string Number, long Limit, long Last, decimal Balance, bool Stopped);

/// <summary>The feeds of a test database, written and read as the owner login.</summary>
internal static class Feeds
{
    public static async Task Start(TestDatabase database, string number, string currency)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "INSERT INTO channels.Feed (AccountNumber, Currency, StartedAt, StartedBy, LastSequenceNumber, LastStatementBalance, ServingLimit) " +
            "VALUES (@number, @currency, '2026-12-22T00:00:00+00:00', N'test', 0, 0, 0)",
            connection);
        command.Parameters.AddWithValue("@number", number);
        command.Parameters.AddWithValue("@currency", currency);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Makes a corporate customer and gives it the account, which has a feed.</summary>
    public static async Task Give(TestDatabase database, string number, string customer)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "INSERT INTO channels.CorporateCustomer (CorporateCustomerId, MadeAt, MadeBy) VALUES (@customer, '2026-12-22T00:00:00+00:00', N'test'); " +
            "INSERT INTO channels.CorporateCustomerAccount (FeedId, CorporateCustomerId, GivenAt, GivenBy) " +
            "SELECT FeedId, @customer, '2026-12-22T00:00:00+00:00', N'test' FROM channels.Feed WHERE AccountNumber = @number;",
            connection);
        command.Parameters.AddWithValue("@customer", customer);
        command.Parameters.AddWithValue("@number", number);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Puts every feed of the store in a backend, as a store is whose feeds were filled from it (CO2 R2).</summary>
    public static async Task PutIn(TestDatabase database, string backend)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand("UPDATE channels.Feed SET Backend = @backend", connection);
        command.Parameters.AddWithValue("@backend", backend);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Writes, for every feed of the store, a backend balance check of a feed with no entry that agreed with a business date, which the bank accepted: what a run of
    /// intake in the backend that the feed is in would have written.
    /// </summary>
    public static async Task AgreedWithNothing(TestDatabase database, string date)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "INSERT INTO channels.AcceptedBusinessDate (BusinessDate, AcceptedAt) VALUES (@date, '2026-12-22T00:00:00+00:00'); " +
            "INSERT INTO channels.BackendBalanceCheck (FeedId, SequenceNumber, Currency, StatementBalance, BackendBalance, CheckedAt, BusinessDate) " +
            "SELECT FeedId, 0, Currency, 0, 0, '2026-12-22T00:00:00+00:00', @date FROM channels.Feed; " +
            "UPDATE channels.Feed SET LastAgreedCheckAt = '2026-12-22T00:00:00+00:00', NextStatementDate = @date;",
            connection);
        command.Parameters.AddWithValue("@date", date);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Runs something while no one can read the feeds. A read does not wait for a writer (READ_COMMITTED_SNAPSHOT), but
    /// it does wait for a change to the table itself. That change is never committed.
    /// </summary>
    public static async Task WhileUnreadable(TestDatabase database, Func<Task> action)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var command = new SqlCommand("ALTER TABLE channels.Feed ADD NeverCommitted int NULL", connection, transaction);
        await command.ExecuteNonQueryAsync();
        await action();
        await transaction.RollbackAsync();
    }

    /// <summary>The feeds of the store by account number, once they are as the test expects, or after 60 seconds.</summary>
    public static async Task<IReadOnlyList<FeedRow>> Once(TestDatabase database, Func<IReadOnlyList<FeedRow>, bool> expected)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        for (var n = 0; ; n++)
        {
            var feeds = await Read(connection);
            if (expected(feeds) || n == 300)
            {
                return feeds;
            }

            await Task.Delay(200);
        }
    }

    /// <summary>The dates of the statement days in the store, as text, once there are so many, or after 60 seconds.</summary>
    public static async Task<IReadOnlyList<string>> StatementDates(TestDatabase database, int count)
    {
        await using var connection = new SqlConnection(database.Owner);
        await connection.OpenAsync();
        for (var n = 0; ; n++)
        {
            await using var command = new SqlCommand("SELECT CONVERT(char(10), StatementDate, 23) FROM channels.StatementDay ORDER BY FeedId, StatementDate", connection);
            var dates = new List<string>();
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    dates.Add(reader.GetString(0));
                }
            }

            if (dates.Count >= count || n == 300)
            {
                return dates;
            }

            await Task.Delay(200);
        }
    }

    private static async Task<IReadOnlyList<FeedRow>> Read(SqlConnection connection)
    {
        await using var command = new SqlCommand(
            "SELECT AccountNumber, ServingLimit, LastSequenceNumber, LastStatementBalance, StoppedSince FROM channels.Feed ORDER BY AccountNumber", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var feeds = new List<FeedRow>();
        while (await reader.ReadAsync())
        {
            feeds.Add(new(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetDecimal(3), !reader.IsDBNull(4)));
        }

        return feeds;
    }
}
