using Microsoft.Data.SqlClient;
using MyBank.Core.Accounts.Domain;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// The balance row of an account, which a transaction of the test's own holds as the module login until the test lets it go (CL7 R9).
/// Held with an update lock, the row stops a posting to the account before it reads the balance. Held with a shared lock, it lets the
/// posting take its own lock and be written, and stops it only where it moves the balance: it is held open after it was written.
/// </summary>
public sealed class HeldBalance : IAsyncDisposable
{
    /// <summary>
    /// The error of a session that SQL Server has ended. It ends one that reads the locks of the server, once in a long while, when
    /// another test drops its database at that moment.
    /// </summary>
    private const int SessionEnded = 596;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly SqlConnection _connection;
    private readonly TestDatabase _database;
    private readonly string _row;

    private HeldBalance(SqlConnection connection, TestDatabase database, string row) => (_connection, _database, _row) = (connection, database, row);

    /// <summary>Holds the row as a posting to the account holds it.</summary>
    public static Task<HeldBalance> AsAPosting(TestDatabase database, AccountNumber account) => Take(database, account, "UPDLOCK");

    /// <summary>Holds the row so that a posting to the account is written, and waits before its balance moves.</summary>
    public static Task<HeldBalance> AfterThePosting(TestDatabase database, AccountNumber account) => Take(database, account, "REPEATABLEREAD");

    private static async Task<HeldBalance> Take(TestDatabase database, AccountNumber account, string hint)
    {
        var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var take = new SqlCommand(
            "DECLARE @account bigint = (SELECT AccountId FROM core.Account WHERE AccountNumber = @number); " +
            $"SELECT %%lockres%% FROM core.AccountBalance WITH ({hint}, ROWLOCK, FORCESEEK) WHERE AccountId = @account",
            connection,
            transaction);
        take.Parameters.AddWithValue("@number", account.Value);
        var row = await take.ExecuteScalarAsync();
        Assert.That(row, Is.Not.Null, "the test has the row");
        return new HeldBalance(connection, database, (string)row!);
    }

    /// <summary>Whether any transaction holds a lock on the balance row of the account.</summary>
    public static async Task<bool> IsHeld(TestDatabase database, AccountNumber account)
    {
        await using var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        await using var find = new SqlCommand(
            "SELECT %%lockres%% FROM core.AccountBalance WHERE AccountId = (SELECT AccountId FROM core.Account WHERE AccountNumber = @number)", connection);
        find.Parameters.AddWithValue("@number", account.Value);
        return await Count(database, (string)(await find.ExecuteScalarAsync())!, "GRANT") > 0;
    }

    /// <summary>Waits until so many requests for the row wait. It asks SQL Server, and lets no fixed time pass.</summary>
    /// <param name="count">How many are to wait.</param>
    /// <param name="asked">What was begun, and is to wait: none of it may end meanwhile.</param>
    public async Task UntilWaiting(int count, params Task[] asked)
    {
        var until = DateTime.UtcNow + Limit;
        while (await WaitingOrNotTold() != count)
        {
            Assert.That(asked.Count(task => task.IsCompleted), Is.Zero, "what was to wait for the balance row has ended");
            Assert.That(DateTime.UtcNow, Is.LessThan(until), $"{count} requests for the balance row never waited at once");
            await Task.Delay(20);
        }
    }

    private async Task<int?> WaitingOrNotTold()
    {
        try
        {
            return await Waiting();
        }
        catch (SqlException error) when (error.Number == SessionEnded)
        {
            return null;
        }
    }

    /// <summary>How many requests for the row wait now: for a lock, or for a stronger one than they hold.</summary>
    private Task<int> Waiting() => Count(_database, _row, "WAIT", "CONVERT");

    private static async Task<int> Count(TestDatabase database, string row, params string[] statuses)
    {
        // Read as the administrator of the test server, in the database, whose own row it is: a key of another table may have the same hash.
        var server = new SqlConnectionStringBuilder((await TestRun.Server()).AdministratorConnectionString) { InitialCatalog = database.Name };
        await using var connection = new SqlConnection(server.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "SELECT COUNT(*) FROM sys.dm_tran_locks AS its INNER JOIN sys.partitions AS part ON part.hobt_id = its.resource_associated_entity_id " +
            "WHERE its.resource_type = 'KEY' AND its.resource_database_id = DB_ID() AND part.object_id = OBJECT_ID('core.AccountBalance') " +
            $"AND its.resource_description = @row AND its.request_status IN ({string.Join(", ", statuses.Select(status => $"'{status}'"))})",
            connection);
        command.Parameters.AddWithValue("@row", row);
        return (int)(await command.ExecuteScalarAsync())!;
    }

    /// <summary>Closing the connection rolls its transaction back, which lets the row go.</summary>
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
