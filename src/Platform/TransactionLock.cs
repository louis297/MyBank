using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MyBank.Platform;

/// <summary>
/// An exclusive application lock (<c>sp_getapplock</c>) that a transaction owns (ADR 0002 points 23 and 38): SQL Server lets it
/// go when the transaction ends, however that happens. Intake takes one to decide about a business date (CH10 R32).
/// </summary>
public static class TransactionLock
{
    /// <summary>
    /// Takes the lock in the transaction that the context is in, waiting for it at most so long. False when it was not granted:
    /// the transaction goes on, without the lock.
    /// </summary>
    public static async Task<bool> TryTake(DbContext context, string name, TimeSpan wait, CancellationToken cancellationToken)
    {
        var transaction = context.Database.CurrentTransaction ?? throw new InvalidOperationException("A lock that a transaction owns is taken in one.");
        await using var command = new SqlCommand(
            "DECLARE @result int; EXEC @result = sp_getapplock @Resource = @name, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = @wait; SELECT @result;",
            (SqlConnection)context.Database.GetDbConnection(),
            (SqlTransaction)transaction.GetDbTransaction());
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@wait", (int)wait.TotalMilliseconds);
        return (int)(await command.ExecuteScalarAsync(cancellationToken))! >= 0;
    }
}
