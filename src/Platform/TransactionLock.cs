using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MyBank.Platform;

/// <summary>How a lock that a transaction owns is held (CL1 R2).</summary>
public enum TransactionLockMode
{
    /// <summary>By any number of transactions at once.</summary>
    Shared,

    /// <summary>By one transaction, while none holds it in shared mode.</summary>
    Exclusive,
}

/// <summary>
/// An application lock (<c>sp_getapplock</c>) that a transaction owns (ADR 0002 points 23 and 38, CL1 R2): SQL Server lets it
/// go when the transaction ends, however that happens. Intake takes one to decide about a business date (CH10 R32), and every
/// change of the new core takes the business date lock (ADR 0003 point 22).
/// </summary>
public static class TransactionLock
{
    private const int TimedOut = -1;
    private const int DeadlockVictim = -3;

    /// <summary>
    /// Takes the lock in exclusive mode in the transaction that the context is in, waiting for it at most so long. False when it
    /// was not granted: the transaction goes on, without the lock.
    /// </summary>
    public static async Task<bool> TryTake(DbContext context, string name, TimeSpan wait, CancellationToken cancellationToken) =>
        await Ask(Connection(context), Transaction(context), name, TransactionLockMode.Exclusive, wait, cancellationToken) >= 0;

    /// <summary>
    /// Takes the lock in the transaction that the context is in, waiting for as long as the lock time-out of its connection. When
    /// it is not granted, the use case ends as one that lost a lock does, and is run again (CL1 R4).
    /// </summary>
    public static Task Take(DbContext context, string name, TransactionLockMode mode, CancellationToken cancellationToken) =>
        Take(Connection(context), Transaction(context), name, mode, cancellationToken);

    internal static async Task Take(SqlConnection connection, SqlTransaction transaction, string name, TransactionLockMode mode, CancellationToken cancellationToken)
    {
        var answer = await Ask(connection, transaction, name, mode, wait: null, cancellationToken);
        if (answer is TimedOut or DeadlockVictim)
        {
            throw new LockNotGrantedException(name);
        }

        if (answer < 0)
        {
            throw new InvalidOperationException($"sp_getapplock answered {answer} for the lock {name}.");
        }
    }

    private static SqlConnection Connection(DbContext context) => (SqlConnection)context.Database.GetDbConnection();

    private static SqlTransaction Transaction(DbContext context) =>
        (SqlTransaction)(context.Database.CurrentTransaction ?? throw new InvalidOperationException("A lock that a transaction owns is taken in one.")).GetDbTransaction();

    /// <summary>What sp_getapplock answers: 0 or 1 when the lock is granted, and a number below zero when it is not. It raises no error.</summary>
    private static async Task<int> Ask(
        SqlConnection connection, SqlTransaction transaction, string name, TransactionLockMode mode, TimeSpan? wait, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(
            "DECLARE @result int, @timeout int = COALESCE(@wait, @@LOCK_TIMEOUT); " +
            "EXEC @result = sp_getapplock @Resource = @name, @LockMode = @mode, @LockOwner = N'Transaction', @LockTimeout = @timeout; SELECT @result;",
            connection,
            transaction);
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@mode", mode.ToString());
        command.Parameters.Add("@wait", SqlDbType.Int).Value = wait is { } given ? (int)given.TotalMilliseconds : DBNull.Value;
        return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}

/// <summary>A lock was not granted within the lock time-out, or its transaction lost a deadlock while it waited (CL1 R4).</summary>
public sealed class LockNotGrantedException(string name) : Exception($"The lock {name} was not granted.");
