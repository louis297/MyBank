using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace MyBank.Platform;

/// <summary>
/// One connection of a module login, and one transaction on it (CL1 R3, ADR 0001 point 21). Each project of the module makes its
/// contexts in it, and what one of them wrote the next one reads. Only the run that made it commits it or rolls it back.
/// </summary>
public sealed class ModuleTransaction
{
    private readonly SqlConnection _connection;
    private readonly SqlTransaction _transaction;

    internal ModuleTransaction(SqlConnection connection, SqlTransaction transaction)
    {
        _connection = connection;
        _transaction = transaction;
    }

    /// <summary>
    /// A context in the transaction. It begins no transaction and commits none, and leaves the connection and the transaction as
    /// they are when it is disposed.
    /// </summary>
    public TContext Context<TContext>(Func<DbContextOptions<TContext>, TContext> make)
        where TContext : DbContext
    {
        // The connection is open already, with its lock time-out, so the interceptor of these options never sets another.
        var context = make(ModuleDatabase.Options<TContext>(_connection));
        try
        {
            context.Database.UseTransaction(_transaction);
            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Takes an application lock that the transaction owns, waiting for as long as the lock time-out of the connection. When it is
    /// not granted, the use case is run again (CL1 R4).
    /// </summary>
    public Task Lock(string name, TransactionLockMode mode, CancellationToken cancellationToken) =>
        TransactionLock.Take(_connection, _transaction, name, mode, cancellationToken);
}

/// <summary>
/// Runs the use cases of a module that span its projects, each in a module transaction (CL1 R3), and again from its start when it
/// lost a lock, as <see cref="ModuleContexts{TContext}.Run{T}"/> does for a use case with one context (CH2 R9). It runs a read that
/// spans them as a picture.
/// </summary>
public sealed class ModuleTransactions(string connectionString, TimeSpan? lockTimeout = null)
{
    /// <summary>
    /// Runs the use case in a fresh module transaction, which commits when the use case has ended. Any failure but a lost lock
    /// reaches the caller as it is, with nothing written, and nothing is run again. That goes for a lost key too, which
    /// <see cref="RecordOnce{T}"/> is for.
    /// </summary>
    public Task<UseCaseOutcome<T>> Run<T>(Func<ModuleTransaction, CancellationToken, Task<T>> useCase, CancellationToken cancellationToken) =>
        LostLocks.RunAgain(
            async () =>
            {
                await using var connection = await ModuleDatabase.OpenConnection(connectionString, lockTimeout, cancellationToken);
                await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
                var value = await useCase(new ModuleTransaction(connection, transaction), cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return value;
            });

    /// <summary>
    /// Runs a use case that reads the record it is about to write, and then writes it (CL3 R1). When a unique key refuses what it
    /// wrote, another request wrote first, and has committed: nothing of the run stays, and the use case is run once more, from
    /// its start, in a fresh module transaction, where it finds that record. A key that is lost again reaches the caller as it is.
    /// </summary>
    public Task<UseCaseOutcome<T>> RecordOnce<T>(Func<ModuleTransaction, CancellationToken, Task<T>> useCase, CancellationToken cancellationToken) =>
        RecordOnce(useCase, runs: 2, cancellationToken);

    /// <summary>
    /// The same for a use case whose record takes the next number of a series (PE4 R13). Many requests at once may each take the number that this one has read, so it
    /// is run again each time that it loses the key.
    /// </summary>
    /// <param name="useCase">The use case.</param>
    /// <param name="runs">How many runs it has at most. A key that is lost in the last of them reaches the caller as it is.</param>
    /// <param name="cancellationToken">Ends the run that is under way.</param>
    public async Task<UseCaseOutcome<T>> RecordOnce<T>(Func<ModuleTransaction, CancellationToken, Task<T>> useCase, int runs, CancellationToken cancellationToken)
    {
        for (var run = 1; run < runs; run++)
        {
            try
            {
                return await Run(useCase, cancellationToken);
            }
            catch (Exception error) when (LostKeys.Is(error))
            {
            }
        }

        return await Run(useCase, cancellationToken);
    }

    /// <summary>
    /// Runs a read that needs one picture of the tables of more than one project (CL7 R1): every statement of every context that is
    /// made in it reads the database as it was when the first of them read. It takes no lock on a row and waits for none. The
    /// transaction is rolled back when the function has ended, so nothing that was written in it by mistake stays. It is run once, and
    /// a failure reaches the caller as it is.
    /// </summary>
    public async Task<T> Picture<T>(Func<ModuleTransaction, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        await using var connection = await ModuleDatabase.OpenConnection(connectionString, lockTimeout, cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Snapshot, cancellationToken);
        return await read(new ModuleTransaction(connection, transaction), cancellationToken);
    }
}
