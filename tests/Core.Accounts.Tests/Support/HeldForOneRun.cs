using Microsoft.Data.SqlClient;
using MyBank.Testing;

namespace MyBank.Core.Accounts.Tests.Support;

/// <summary>
/// The clock of a use case that is to lose a lock once and no more (CL2 R15, CL6 R13), with a table that a transaction of the test's own holds as
/// the module login: others read the table, and none writes to it. A use case reads the clock once in each of its runs, after it has read
/// what is there and before it writes. So the write of the first run waits for the table until it loses the lock, and the second run, which
/// reads the clock before its write, finds the table let go.
/// </summary>
public sealed class HeldForOneRun : TimeProvider, IAsyncDisposable
{
    private readonly SqlConnection _connection;
    private readonly SqlTransaction _transaction;
    private readonly TimeProvider _clock;
    private int _reads;

    private HeldForOneRun(SqlConnection connection, SqlTransaction transaction, TimeProvider clock) =>
        (_connection, _transaction, _clock) = (connection, transaction, clock);

    /// <summary>How often the clock was read: how many times the use case was run.</summary>
    public int Reads => _reads;

    public static async Task<HeldForOneRun> Take(TestDatabase database, string table, TimeProvider clock)
    {
        var connection = new SqlConnection(database.Core);
        await connection.OpenAsync();
        var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var take = new SqlCommand($"SELECT COUNT(*) FROM {table} WITH (TABLOCKX, HOLDLOCK)", connection, transaction);
        await take.ExecuteScalarAsync();
        return new HeldForOneRun(connection, transaction, clock);
    }

    public override DateTimeOffset GetUtcNow()
    {
        if (Interlocked.Increment(ref _reads) == 2)
        {
            _transaction.Rollback();
        }

        return _clock.GetUtcNow();
    }

    /// <summary>Closing the connection lets the table go, if the clock was not read twice.</summary>
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
